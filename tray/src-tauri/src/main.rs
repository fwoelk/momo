// XR Claw Tray shell (#396): a hidden window runs ui/shell.mjs, which holds the model and builds the native tray menu.
// This side only runs a fixed set of read-only probes and ticks every 10 s. It holds no service logic; it reads the token only when opening OpenClaw in the browser.
#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

use std::io::Read;
use std::net::{SocketAddr, TcpStream};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::time::{Duration, Instant};
use tauri::{ActivationPolicy, Emitter};

const POLL: Duration = Duration::from_secs(10);
const GATEWAY: &str = "127.0.0.1:18789";   // the Gateway through the SSH tunnel
const DEFAULT_HTTPS_PORT: u16 = 18443;     // Caddy HTTPS reverse proxy in Wi-Fi mode (ADR 0032)

fn parse_port(text: &str) -> Option<u16> {
    let port: u16 = text.trim().parse().ok()?;
    (port > 0).then_some(port)
}

fn parse_plist_https_port(plist: &str) -> Option<u16> {
    let after_key = plist.split("<key>XRCLAW_HTTPS_PORT</key>").nth(1)?;
    let after_open = after_key.split("<string>").nth(1)?;
    let value = after_open.split("</string>").next()?;
    parse_port(value)
}

fn parse_plist_wifi_mode(plist: &str) -> bool {
    plist.contains("<string>--wifi</string>")
}

struct Paths {
    root: PathBuf,
    home: String,
    sys: PathBuf,
}

impl Paths {
    fn current() -> Self {
        Self { root: root(), home: home(), sys: system_dir() }
    }

    fn is_installed(&self) -> bool {
        !self.root.as_os_str().is_empty()
            && canonical_or_self(&self.root) == canonical_or_self(&self.sys.join("server"))
    }

    fn config_dir(&self) -> PathBuf {
        if self.is_installed() {
            self.sys.join("config")
        } else {
            self.root.join("UserSettings")
        }
    }

    fn data_dir(&self) -> PathBuf {
        if self.is_installed() {
            self.sys.join("data")
        } else {
            PathBuf::from(&self.home).join(".xrclaw")
        }
    }

    fn launchagent_plist(&self) -> PathBuf {
        if self.is_installed() {
            self.root.join("de.haw-kiel.xrclaw-server.plist")
        } else {
            PathBuf::from(&self.home).join("Library/LaunchAgents/de.haw-kiel.xrclaw-server.plist")
        }
    }
}

fn launchagent_plist() -> Option<String> {
    std::fs::read_to_string(Paths::current().launchagent_plist()).ok()
}

fn configured_mode() -> &'static str {
    match launchagent_plist() {
        Some(plist) if parse_plist_wifi_mode(&plist) => "wifi",
        Some(_) => "cable",
        None => "",
    }
}

fn https_port() -> u16 {
    if let Ok(val) = std::env::var("XRCLAW_HTTPS_PORT") {
        if let Some(port) = parse_port(&val) {
            return port;
        }
    }
    if let Some(plist) = launchagent_plist() {
        if let Some(port) = parse_plist_https_port(&plist) {
            return port;
        }
    }
    DEFAULT_HTTPS_PORT
}

// This XR Claw.app: <app>/Contents/MacOS/<binary>.
fn this_app() -> Option<PathBuf> {
    std::env::current_exe().ok()?.ancestors().nth(3).map(PathBuf::from)
}

// The version of XR Claw.app on disk, which an Update replaces while the tray runs (#412): Contents/Resources/VERSION, which the
// DMG build writes. Empty in an app built by tools/build-tray.sh alone.
fn bundle_version() -> String {
    let version = this_app().and_then(|app| std::fs::read_to_string(app.join("Contents/Resources/VERSION")).ok());
    version.unwrap_or_default().trim().to_string()
}

const DEFAULT_SYSTEM_DIR: &str = "/Library/Application Support/XRClaw";

fn system_dir() -> PathBuf {
    std::env::var_os("XRCLAW_SYSTEM_DIR")
        .filter(|v| !v.is_empty())
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from(DEFAULT_SYSTEM_DIR))
}

fn canonical_or_self(path: &Path) -> PathBuf {
    std::fs::canonicalize(path).unwrap_or_else(|_| path.to_path_buf())
}

// What the installer recorded in <system_dir>/install (#437): the version, the server folder (second line) and the app.
// Empty when that folder holds no XR Claw.
fn install_record(sys: &Path) -> Option<(String, PathBuf)> {
    let record = std::fs::read_to_string(sys.join("install")).ok()?;
    let folder = PathBuf::from(record.lines().nth(1)?);
    folder.join("xr-claw-autostart.sh").is_file().then_some((record, folder))
}

// The install folder the XR Claw Installer recorded, when the record names this app as the one it put into Applications (#447).
// A build of its own (tools/build-tray.sh) is not that app, even on a Mac with XR Claw installed.
fn recorded_folder(sys: &Path, app: &Path) -> Option<PathBuf> {
    let (record, folder) = install_record(sys)?;
    let named = PathBuf::from(record.lines().nth(2)?);
    (canonical_or_self(&named) == canonical_or_self(app)).then_some(folder)
}

fn installed_folder() -> Option<PathBuf> {
    recorded_folder(&system_dir(), &this_app()?)
}

// The folder the XR Claw Installer recorded, when it holds the headset script and an APK (#433). Only the installed app has one.
fn headset_install_folder() -> Option<PathBuf> {
    let folder = installed_folder()?;
    let has_apk = std::fs::read_dir(&folder).ok()?.flatten().any(|f| {
        let name = f.file_name().to_string_lossy().into_owned();
        name.starts_with("XRClaw-v") && name.ends_with(".apk")
    });
    (has_apk && folder.join("install-xr-claw-headset.sh").is_file()).then_some(folder)
}

// Where the scripts live: XR_CLAW_HOME, else for the installed app the recorded install folder (#410, #447), else the folder that
// holds this app (the XR Claw Server package, #400), else the checkout the app was built from.
fn root() -> PathBuf {
    let recorded = installed_folder();
    let beside = std::env::current_exe().ok()
        .and_then(|exe| exe.ancestors().nth(4).map(PathBuf::from))
        .filter(|dir| dir.join("xr-claw-autostart.sh").exists());
    std::env::var_os("XR_CLAW_HOME")
        .map(PathBuf::from)
        .or(recorded)
        .or(beside)
        .or_else(|| option_env!("XR_CLAW_ROOT").map(PathBuf::from))
        .unwrap_or_default()
}

// Runs a program to its end (at most `secs`, then it is killed) with a PATH that finds Homebrew tools. Returns whether it exited 0
// and, when `capture`, its stdout. With no capture nothing is kept: nothing here may log the token.
fn run(program: &str, args: &[&str], secs: u64, capture: bool) -> (bool, String) {
    let path = format!("/usr/local/bin:/opt/homebrew/bin:/usr/bin:/bin:/usr/sbin:/sbin:{}", std::env::var("PATH").unwrap_or_default());
    let stdout = if capture { Stdio::piped() } else { Stdio::null() };
    let Ok(mut child) = Command::new(program).args(args).env("PATH", path).stdin(Stdio::null()).stdout(stdout).stderr(Stdio::null()).spawn() else {
        return (false, String::new());
    };
    let start = Instant::now();
    let ok = loop {
        match child.try_wait() {
            Ok(Some(status)) => break status.success(),
            Ok(None) if start.elapsed() < Duration::from_secs(secs) => std::thread::sleep(Duration::from_millis(20)),
            _ => { let _ = child.kill(); let _ = child.wait(); break false; }
        }
    };
    let mut text = String::new();
    if let Some(mut out) = child.stdout.take() { let _ = out.read_to_string(&mut text); }
    (ok, text)
}

fn output(program: &str, args: &[&str], secs: u64) -> String {
    run(program, args, secs, true).1
}

fn succeeds(program: &str, args: &[&str], secs: u64) -> bool {
    run(program, args, secs, false).0
}

// The only probes there are. Each returns raw text; ui/tray-probes.mjs parses it.
#[tauri::command]
async fn probe(name: String) -> String {
    let paths = Paths::current();
    match name.as_str() {
        "port:8080" | "port:8090" | "port:8100" | "port:18789" => {
            let port: u16 = name[5..].parse().unwrap_or(0);
            let addr = SocketAddr::from(([127, 0, 0, 1], port));
            TcpStream::connect_timeout(&addr, Duration::from_secs(1)).is_ok().to_string()
        }
        "port:https" => {
            let addr = SocketAddr::from(([127, 0, 0, 1], https_port()));
            TcpStream::connect_timeout(&addr, Duration::from_secs(1)).is_ok().to_string()
        }
        "bundle-version" => bundle_version(),
        "installed" => installed_folder().is_some().to_string(),   // this app is the one the installer recorded (#454)
        "configured-mode" => configured_mode().to_string(),
        // The HTTP code and curl's exit code, e.g. "200 0"; ui/tray-probes.mjs tells a timeout (28) from a refusal.
        "gateway" => output("/usr/bin/curl", &["-s", "-o", "/dev/null", "-m", "3", "-w", "%{http_code} %{exitcode}", &format!("http://{GATEWAY}/")], 4),
        "https-port" => https_port().to_string(),
        "lsof" => {
            let https_filter = format!("-iTCP:{}", https_port());
            output("/usr/sbin/lsof", &["-nP", "-iTCP:8080", &https_filter, "-sTCP:LISTEN"], 3)
        }
        "address" => {
            let a = output("/usr/sbin/ipconfig", &["getifaddr", "en0"], 2);
            if a.trim().is_empty() { output("/usr/sbin/ipconfig", &["getifaddr", "en1"], 2) } else { a }
        }
        "multipass" => output("multipass", &["info", "openclaw"], 8),
        "multipass-record" => std::fs::read_to_string(paths.data_dir().join("multipass-vm")).unwrap_or_default(),
        "gateway-ssh" => std::fs::read_to_string(paths.config_dir().join("OpenClawSsh.txt")).unwrap_or_default(),
        "job" => paths.launchagent_plist().exists().to_string(),
        "job-loaded" => {
            let uid = output("/usr/bin/id", &["-u"], 2);
            succeeds("/bin/launchctl", &["print", &format!("gui/{}/de.haw-kiel.xrclaw-server", uid.trim())], 5).to_string()
        }
        "headset-apk" => headset_install_folder().is_some().to_string(),
        "headset-apps" => output(paths.root.join("tools/adb.sh").to_str().unwrap_or(""), &["shell", "pm", "list", "packages", "de.hawkiel.xrclaw"], 8),
        "headset-versions" => output("/bin/sh", &["-c", &format!("'{}' shell 'for p in $(pm list packages de.hawkiel.xrclaw | cut -d: -f2); do echo \"== $p\"; dumpsys package $p | grep versionName; done'", paths.root.join("tools/adb.sh").to_string_lossy().replace('\'', ""))], 15),
        "adb" => output(paths.root.join("tools/adb.sh").to_str().unwrap_or(""), &["devices"], 5),
        _ => String::new(),
    }
}

fn home() -> String {
    std::env::var("HOME").unwrap_or_default()
}

// A held marker (#397): an empty file <data_dir>/held/<part>.
fn marker(part: &str) -> PathBuf {
    Paths::current().data_dir().join("held").join(part)
}

// Resolves the SSH destination for the OpenClaw Server without requiring an active tunnel socket.
fn openclaw_ssh_target(paths: &Paths) -> Option<String> {
    let raw = std::env::var("OPENCLAW_SSH").ok()
        .or_else(|| std::fs::read_to_string(paths.config_dir().join("OpenClawSsh.txt")).ok())?;
    let trimmed = raw.trim();
    if trimmed.is_empty() { return None; }
    if trimmed.contains(':') && !trimmed.starts_with("ssh://") {
        Some(format!("ssh://{trimmed}"))
    } else {
        Some(trimmed.to_string())
    }
}

fn step_needs_account_bootstrap(name: &str) -> bool {
    matches!(
        name,
        "gateway.start" | "gateway.stop" | "gateway.restart" | "vm.start" | "vm.stop" | "vm.restart"
    )
}

// The only steps there are (planned by plan() in ui/tray-model.mjs). Anything else does nothing. There is no shell, no argument
// from the UI beyond the step name, and no password: the one step that needs sudo (enable) opens Terminal.
#[tauri::command]
async fn step(name: String) -> bool {
    tauri::async_runtime::spawn_blocking(move || {
    let paths = Paths::current();
    let autostart = paths.root.join("xr-claw-autostart.sh").to_str().unwrap_or("").to_string();
    let autostart = autostart.as_str();
    let ssh_target = openclaw_ssh_target(&paths);
    let over_ssh = |cmd: &str, secs: u64| -> bool {
        let Some(ref target) = ssh_target else { return false; };
        succeeds("/usr/bin/ssh", &["-S", "none", "-o", "BatchMode=yes", "-o", "UseKeychain=yes", "-o", "ConnectTimeout=10", target, cmd], secs)
    };
    let bootstrap = paths.root.join("tools/xrclaw-account-bootstrap.sh");
    if step_needs_account_bootstrap(name.as_str()) && bootstrap.is_file() {
        // Room for starting a stopped VM and for the minute the bootstrap waits for macOS's Local Network permission (#416).
        let _ = succeeds(bootstrap.to_str().unwrap_or(""), &[], 180);
    }
    let gateway = |verb: &str| over_ssh(&format!("systemctl --user {verb} openclaw-gateway"), 60);
    let vm = |verb: &str| succeeds("multipass", &[verb, "openclaw"], 180);
    match name.as_str() {
        "job.start" => succeeds(autostart, &["start"], 180),
        "job.stop" => succeeds(autostart, &["stop"], 60),
        "gateway.start" => gateway("start"),
        "gateway.stop" => gateway("stop"),
        "gateway.restart" => gateway("restart"),
        "vm.start" => {
            if !vm("start") { return false; }
            // Wait briefly for sshd inside the VM to accept connections before gateway.start runs.
            let deadline = Instant::now() + Duration::from_secs(20);
            while Instant::now() < deadline {
                if over_ssh("true", 5) { return true; }
                std::thread::sleep(Duration::from_secs(1));
            }
            true
        }
        "vm.stop" => vm("stop"),
        "vm.restart" => vm("restart"),
        "hold:gateway" | "hold:vm" => {
            let path = marker(&name[5..]);
            std::fs::create_dir_all(path.parent().unwrap()).is_ok() && std::fs::write(path, "").is_ok()
        }
        "release:gateway" | "release:vm" => { let _ = std::fs::remove_file(marker(&name[8..])); true }
        "release:all" => { for p in ["gateway", "vm"] { let _ = std::fs::remove_file(marker(p)); } true }
        "headset.reverse" => succeeds(paths.root.join("tools/switch-mode.sh").to_str().unwrap_or(""), &["reverse"], 30),
        "terminal:enable" => {
            let script = autostart.to_string();
            if script.is_empty() || script.contains(['"', '\\', '\'']) { return false; }
            let apple = format!("tell application \"Terminal\" to do script \"'{script}' enable\"\ntell application \"Terminal\" to activate");
            succeeds("/usr/bin/osascript", &["-e", &apple], 10)
        }
        _ => false,
    }})
    .await
    .unwrap_or(false)
}

#[tauri::command]
fn app_info() -> String {
    option_env!("XR_CLAW_VERSION").unwrap_or("").to_string()
}

#[tauri::command]
fn copyright() -> String {
    option_env!("XR_CLAW_COPYRIGHT").unwrap_or("").to_string()
}

// Opens the Gateway in the default browser with the token in the URL fragment (#399). The token comes, as in the other tools, from
// OPENCLAW_GATEWAY_TOKEN, else from UserSettings/OpenClawToken.txt, and is read at the moment of opening; it is never returned to
// the UI, stored or logged. Without a token nothing opens and a notification says why. While `open` starts, the URL is visible to
// `ps` for a moment; macOS offers no way to hand a URL to `open` otherwise.
#[tauri::command]
fn open_openclaw() {
    let token_path = Paths::current().config_dir().join("OpenClawToken.txt");
    let token = std::env::var("OPENCLAW_GATEWAY_TOKEN")
        .or_else(|_| std::fs::read_to_string(&token_path))
        .unwrap_or_default();
    let token: String = token.chars().filter(|c| !c.is_whitespace()).collect();
    if token.is_empty() {
        let message = "display notification \"No OpenClaw token: set OPENCLAW_GATEWAY_TOKEN or write UserSettings/OpenClawToken.txt.\" with title \"XR Claw\"";
        let _ = Command::new("/usr/bin/osascript").args(["-e", message]).spawn();
        return;
    }
    let _ = Command::new("/usr/bin/open").arg(format!("http://{GATEWAY}/#token={token}")).stdout(Stdio::null()).stderr(Stdio::null()).spawn();
}

#[tauri::command]
fn open_url(url: String) {
    if url.starts_with("https://") {
        let _ = Command::new("/usr/bin/open").arg(url).spawn();
    }
}

// The logs (#399): a fixed set, each a named command; the UI passes only the name.
#[tauri::command]
fn open_log(which: String) {
    let paths = Paths::current();
    let q = paths.root.to_string_lossy().replace('\'', "'\\''");
    let terminal = match which.as_str() {
        "server" => {
            let shared_log = paths.data_dir().join("xrclaw-server.log");
            let log = if shared_log.is_file() {
                shared_log.to_string_lossy().into_owned()
            } else {
                std::env::var("HOME").map(|h| format!("{h}/Library/Logs/xrclaw-server.log")).unwrap_or_default()
            };
            let _ = Command::new("/usr/bin/open").args(["-a", "Console", &log]).spawn();
            return;
        }
        "gateway" => format!("cd '{q}' && bash -c '. tools/openclaw-server-ssh.sh && exec ssh -t \"$OPENCLAW_SSH\" journalctl --user -u openclaw-gateway -f'"),
        "headset" => format!("cd '{q}' && tools/headset-logcat.sh"),
        _ => return,
    };
    open_in_terminal(&format!("log-{which}"), &terminal);
}

// Runs <commands> in a new Terminal window. A second Terminal instance: with "Prefer tabs: Always", any window of the running one
// becomes a tab. A .command file needs no Apple events; no saved windows are restored into the new instance. The file is written
// here, so it carries no quarantine flag and macOS opens it, unlike the files of a downloaded app.
fn open_in_terminal(name: &str, commands: &str) {
    let dir = PathBuf::from(home()).join("Library/Caches/de.haw-kiel.xr-claw");
    let file = dir.join(format!("{name}.command"));
    let written = std::fs::create_dir_all(&dir)
        .and_then(|_| std::fs::write(&file, format!("#!/bin/sh\n{commands}\n")))
        .and_then(|_| std::fs::set_permissions(&file, std::os::unix::fs::PermissionsExt::from_mode(0o700)));
    if written.is_ok() {
        let _ = Command::new("/usr/bin/open").args(["-n", "-a", "Terminal"]).arg(&file).args(["--args", "-ApplePersistenceIgnoreState", "YES"]).spawn();
    }
}

fn single_quoted(text: &str) -> String {
    text.replace('\'', "'\\''")
}

// Install on Headset (#433): the XR Claw Installer's headset script from the install folder, with the APK there. It is told the
// OpenClaw Server's SSH target, so it does not ask; --wait guides through connecting the headset.
#[tauri::command]
fn open_headset_install() {
    let Some(folder) = headset_install_folder() else { return };
    let ssh = openclaw_ssh_target(&Paths::current()).map(|t| format!("OPENCLAW_SSH='{}' ", single_quoted(&t))).unwrap_or_default();
    open_in_terminal("headset-install", &format!("cd '{}' && {ssh}bash install-xr-claw-headset.sh --wait", single_quoted(&folder.to_string_lossy())));
}

// Uninstall from Headset (#433): the small list of the installed apps, `choose from list` with several selections. The UI passes only
// names read from the headset; an empty list says so. Returns the chosen names, none when cancelled.
#[tauri::command]
async fn choose_headset_apps(items: Vec<String>) -> Vec<String> {
    tauri::async_runtime::spawn_blocking(move || {
        if !items.iter().all(|i| valid_headset_label(i)) { return Vec::new(); }
        let title = "with title \"Uninstall from Headset\"";
        let script = if items.is_empty() {
            format!("display dialog \"No XR Claw app on the headset.\" buttons {{\"OK\"}} default button \"OK\" {title}\nreturn \"\"")
        } else {
            let list = items.iter().map(|i| format!("\"{i}\"")).collect::<Vec<_>>().join(", ");
            format!("set chosen to choose from list {{{list}}} {title} with prompt \"Remove these XR Claw apps and their data from the headset:\" with multiple selections allowed\nif chosen is false then return \"\"\nset AppleScript's text item delimiters to linefeed\nreturn chosen as text")
        };
        let Ok(out) = Command::new("/usr/bin/osascript").args(["-e", &script]).output() else { return Vec::new() };
        String::from_utf8_lossy(&out.stdout).lines().map(str::trim).filter(|l| items.iter().any(|i| i == l)).map(String::from).collect()
    }).await.unwrap_or_default()
}

// An app as the list shows it: its name, or its full version as About shows it ('v0.5.2-3-gabc1234', 'dev v0.6.0-rc1-30-g95b3724').
fn valid_headset_label(label: &str) -> bool {
    let version = |v: &str| v.starts_with('v') && v.chars().all(|c| c.is_ascii_alphanumeric() || c == '.' || c == '-');
    valid_headset_app(label) || version(label) || label.strip_prefix("dev ").is_some_and(version)
}

// A name as listed: 'v0.5.0', 'dev', or 'dev <full version>' as About shows it (e.g. 'dev v0.6.0-rc1-30-g95b3724-dirty').
fn valid_headset_app(name: &str) -> bool {
    name == "dev" || name.strip_prefix("dev v").is_some_and(|v| !v.is_empty() && v.chars().all(|c| c.is_ascii_alphanumeric() || c == '.' || c == '-')) || name.strip_prefix('v').is_some_and(|v| {
        let parts: Vec<&str> = v.split('.').collect();
        parts.len() == 3 && parts.iter().all(|p| !p.is_empty() && p.chars().all(|c| c.is_ascii_digit()))
    })
}

#[tauri::command]
fn open_headset_uninstall(apps: Vec<String>) {
    if apps.is_empty() || !apps.iter().all(|a| valid_headset_app(a)) { return; }
    let folder = installed_folder().filter(|f| f.join("uninstall-xr-claw-headset.sh").is_file());
    let (dir, script) = match folder {
        Some(f) => (f.clone(), "uninstall-xr-claw-headset.sh".to_string()),
        None => (root(), "tools/uninstall-xr-claw-headset.sh".to_string()),
    };
    let runs = apps.iter().map(|a| format!("bash {script} {a}")).collect::<Vec<_>>().join("; ");
    open_in_terminal("headset-uninstall", &format!("cd '{}' && {runs}", single_quoted(&dir.to_string_lossy())));
}

// Check for Updates (#453, ADR 0036): GitHub's latest release of fwoelk/momo, unauthenticated, read only when the user asks. Raw
// text for tray-probes.mjs; nothing when GitHub does not answer or refuses (a 403 of the rate limit as any other failure).
const LATEST_RELEASE: &str = "https://api.github.com/repos/fwoelk/momo/releases/latest";
const RELEASE_DOWNLOADS: &str = "https://github.com/fwoelk/momo/releases/download/";
const RELEASE_PAGES: &str = "https://github.com/fwoelk/momo/";

#[tauri::command]
async fn latest_release() -> String {
    tauri::async_runtime::spawn_blocking(|| {
        let (ok, text) = run("/usr/bin/curl", &["-fsSL", "--max-time", "20", "-H", "Accept: application/vnd.github+json",
            "-H", "User-Agent: XR-Claw-Tray", LATEST_RELEASE], 25, true);
        if ok { text } else { String::new() }
    }).await.unwrap_or_default()
}

// A version as the dialogs show it: 'v0.6.0', 'dev v0.6.0-1-gabc1234-dirty'; nothing that could end an AppleScript string.
fn valid_version(v: &str) -> bool {
    let v = v.strip_prefix("dev ").unwrap_or(v);
    v.starts_with('v') && v.chars().all(|c| c.is_ascii_alphanumeric() || c == '.' || c == '-')
}

// The DMG's file name from its release asset URL: XRClaw-v<version>.dmg, nothing else.
fn dmg_name(url: &str) -> Option<&str> {
    let name = url.strip_prefix(RELEASE_DOWNLOADS)?.rsplit('/').next()?;
    let version = name.strip_prefix("XRClaw-")?.strip_suffix(".dmg")?;
    valid_version(version).then_some(name)
}

// The last percentage curl's progress bar (-#) printed: "\r####    42.3%" -> 42.
fn progress_percent(text: &str) -> Option<u8> {
    let end = text.rfind('%')?;
    let start = text[..end].rfind(|c: char| !(c.is_ascii_digit() || c == '.')).map_or(0, |i| i + 1);
    text[start..end].parse::<f32>().ok().map(|p| p.clamp(0.0, 100.0) as u8)
}

fn osascript(script: &str) -> String {
    Command::new("/usr/bin/osascript").args(["-e", script]).output()
        .map(|o| String::from_utf8_lossy(&o.stdout).into_owned()).unwrap_or_default()
}

// Downloads the release's DMG into ~/Downloads with curl, emitting "download-progress" (0-100) as it goes. Returns its path, or
// nothing when the download failed. Written by curl, the DMG carries no quarantine flag, so it opens without "Open Anyway".
#[tauri::command]
async fn download_dmg(app: tauri::AppHandle, url: String) -> String {
    tauri::async_runtime::spawn_blocking(move || {
        let Some(name) = dmg_name(&url) else { return String::new() };
        let dir = PathBuf::from(home()).join("Downloads");
        let file = dir.join(name);
        let part = dir.join(format!("{name}.part"));
        let Ok(mut child) = Command::new("/usr/bin/curl")
            .args(["-fL", "-#", "--connect-timeout", "20", "--speed-limit", "1000", "--speed-time", "60", "-o"]).arg(&part).arg(&url)
            .stdin(Stdio::null()).stdout(Stdio::null()).stderr(Stdio::piped()).spawn() else { return String::new() };
        if let Some(mut err) = child.stderr.take() {
            let (mut buf, mut last) = ([0u8; 512], None);
            while let Ok(n) = err.read(&mut buf) {
                if n == 0 { break; }
                let percent = progress_percent(&String::from_utf8_lossy(&buf[..n]));
                if percent.is_some() && percent != last { last = percent; let _ = app.emit("download-progress", percent); }
            }
        }
        let ok = child.wait().is_ok_and(|s| s.success()) && std::fs::rename(&part, &file).is_ok();
        if !ok { let _ = std::fs::remove_file(&part); return String::new(); }
        file.to_string_lossy().into_owned()
    }).await.unwrap_or_default()
}

// Opens the downloaded DMG: macOS mounts it and shows the XR Claw Installer, which runs the Update.
#[tauri::command]
fn open_dmg(path: String) {
    let downloads = PathBuf::from(home()).join("Downloads");
    let file = PathBuf::from(&path);
    if file.parent() == Some(downloads.as_path()) && file.file_name().and_then(|n| n.to_str()).is_some_and(|n| n.starts_with("XRClaw-v") && n.ends_with(".dmg")) {
        let _ = Command::new("/usr/bin/open").arg(file).spawn();
    }
}

// "XR Claw vX.Y.Z is available" with Download and Cancel. True for Download.
#[tauri::command]
async fn ask_download(version: String) -> bool {
    if !valid_version(&version) { return false; }
    tauri::async_runtime::spawn_blocking(move || {
        osascript(&format!("display dialog \"XR Claw {version} is available.\" with title \"Check for Updates\" buttons {{\"Cancel\", \"Download\"}} default button \"Download\" cancel button \"Cancel\""))
            .contains("button returned:Download")
    }).await.unwrap_or(false)
}

#[tauri::command]
async fn tell_up_to_date(version: String) {
    let version = if valid_version(&version) { format!(" ({version})") } else { String::new() };
    let _ = tauri::async_runtime::spawn_blocking(move || {
        osascript(&format!("display dialog \"XR Claw is up to date{version}.\" with title \"Check for Updates\" buttons {{\"OK\"}} default button \"OK\""));
    }).await;
}

// The fallback of every failure: the check (no answer from GitHub), a release without a DMG, a failed download. Opens the release
// page when the user asks for it.
#[tauri::command]
async fn offer_release_page(reason: String, version: String, url: String) {
    if !url.starts_with(RELEASE_PAGES) || !(version.is_empty() || valid_version(&version)) { return; }
    let text = match reason.as_str() {
        "check" => "Could not check for updates: GitHub did not answer.".to_string(),
        "noDmg" => format!("XR Claw {version} is available, but its release has no DMG to download."),
        "download" => format!("The download of XR Claw {version} failed."),
        _ => return,
    };
    let _ = tauri::async_runtime::spawn_blocking(move || {
        let answer = osascript(&format!("display dialog \"{text} You can download it from the release page.\" with title \"Check for Updates\" buttons {{\"Cancel\", \"Open Release Page\"}} default button \"Open Release Page\" cancel button \"Cancel\""));
        if answer.contains("button returned:Open Release Page") { open_url(url); }
    }).await;
}

// Uninstall XR Claw… (#454, #451): native dialogs, then the machine-wide uninstaller's unattended mode (#452) behind one
// administrator dialog. The UI passes only group keys; each maps to the uninstaller's flag, the label the uninstaller prints for
// the group (which the result dialog shows) and the checklist's hint after that label.
const UNINSTALL_GROUPS: [(&str, &str, &str, &str); 4] = [
    ("voiceprints", "--voiceprints", "Voiceprints and logs", ""),
    ("speechModels", "--speech-models", "Speech models", " (a new install downloads them again)"),
    ("vm", "--vm", "The VM, with Momo's memory", ""),
    ("homebrew", "--homebrew", "whisper-cpp, uv and caddy", " (other programs may use them)"),
];
const ALWAYS_REMOVED: &str = "XR Claw.app, the program files, autostart, the firewall rule, the installation record, the certificate authority of Wi-Fi mode, the OpenClaw Server's token, SSH target and passphrase, and XR Claw's SSH key";
const HEADSET_HINT: &str = "On the headset, remove the XR Claw client in App Library > Unknown Sources > ⋯ > Uninstall.";

// Text inside an AppleScript string literal.
fn applescript_text(text: &str) -> String {
    text.replace('\\', "\\\\").replace('"', "\\\"")
}

fn group(key: &str) -> Option<(&'static str, &'static str, &'static str, &'static str)> {
    UNINSTALL_GROUPS.iter().copied().find(|(k, _, _, _)| *k == key)
}

// The machine-wide uninstaller of the recorded installation (#437), else where it would be.
fn uninstaller() -> PathBuf {
    install_record(&system_dir()).map(|(_, f)| f).unwrap_or_else(|| system_dir().join("server")).join("uninstall-xr-claw-server.sh")
}

// The command the administrator dialog runs: the uninstaller unattended as root, for the account that runs this tray (no
// SUDO_USER there), with one flag per chosen group. --from-tray keeps this tray running: it shows the result and quits itself. Its group lines and then its exit status come back on standard output, as
// `do shell script` keeps standard output only when the command succeeds. None for a path or name it cannot quote.
fn uninstall_command(script: &Path, user: &str, groups: &[String]) -> Option<String> {
    let script = script.to_str()?;
    let name_ok = !user.is_empty() && user.chars().all(|c| c.is_ascii_alphanumeric() || matches!(c, '.' | '_' | '-'));
    if script.contains(['\'', '"', '\\']) || !name_ok { return None; }
    let flags: String = groups.iter().filter_map(|g| group(g)).map(|(_, flag, _, _)| format!(" {flag}")).collect();
    Some(format!("'{script}' --unattended --from-tray --user {user}{flags} 2>/dev/null; echo \"exit: $?\""))
}

// What one administrator dialog did. Only an answer of the uninstaller (its exit line) counts as a run; a cancel or a refusal
// (a wrong password, an authorization error) removed nothing.
#[derive(serde::Serialize, Debug, PartialEq)]
struct UninstallRun {
    cancelled: bool,
    ran: bool,
    ok: bool,          // the uninstaller exited 0
    lines: String,     // its result lines
    error: String,     // why it did not run
    command: String,   // its Terminal command with sudo
}

// osascript's exit, standard output and error -> UninstallRun.
fn uninstall_run(success: bool, stdout: &str, stderr: &str, command: String) -> UninstallRun {
    let not_run = |cancelled: bool, error: &str| UninstallRun { cancelled, ran: false, ok: false, lines: String::new(), error: error.to_string(), command: command.clone() };
    if !success {
        let error = stderr.trim();
        return not_run(error.contains("-128"), error.strip_prefix("execution error: ").unwrap_or(error));   // -128: User canceled.
    }
    let mut lines: Vec<&str> = stdout.lines().collect();
    let Some(status) = lines.iter().rposition(|l| l.starts_with("exit: ")) else { return not_run(false, "the uninstaller did not run.") };
    let ok = lines[status] == "exit: 0";
    lines.truncate(status);
    UninstallRun { cancelled: false, ran: true, ok, lines: lines.join("\n"), error: String::new(), command }
}

// The checklist, all unticked. The chosen group keys; None when cancelled.
#[tauri::command]
async fn choose_uninstall() -> Option<Vec<String>> {
    tauri::async_runtime::spawn_blocking(|| {
        let list = UNINSTALL_GROUPS.iter().map(|(_, _, label, hint)| format!("\"{}\"", applescript_text(&format!("{label}{hint}")))).collect::<Vec<_>>().join(", ");
        let out = osascript(&format!("set chosen to choose from list {{{list}}} with title \"Uninstall XR Claw\" with prompt \"XR Claw.app and its program files are always removed. Also remove:\" OK button name \"Continue\" with multiple selections allowed and empty selection allowed\nif chosen is false then return \"cancel\"\nset AppleScript's text item delimiters to linefeed\nreturn \"ok\" & linefeed & (chosen as text)"));
        let mut lines = out.lines().map(str::trim);
        if lines.next() != Some("ok") { return None; }
        let chosen: Vec<&str> = lines.collect();
        Some(UNINSTALL_GROUPS.iter().filter(|(_, _, label, hint)| chosen.contains(&format!("{label}{hint}").as_str())).map(|(key, _, _, _)| key.to_string()).collect())
    }).await.unwrap_or(None)
}

// The confirmation listing what goes and what stays. True for Uninstall.
#[tauri::command]
async fn confirm_uninstall(groups: Vec<String>) -> bool {
    tauri::async_runtime::spawn_blocking(move || {
        let (chosen, kept): (Vec<_>, Vec<_>) = UNINSTALL_GROUPS.iter().partition(|(key, _, _, _)| groups.iter().any(|g| g == key));
        let names = |l: &[&(&str, &str, &str, &str)]| if l.is_empty() { "nothing".to_string() } else { l.iter().map(|(_, _, label, _)| *label).collect::<Vec<_>>().join(", ") };
        let text = format!("This removes {ALWAYS_REMOVED}.\n\nAlso removed: {}.\nKept: {}.\n\nThe services stop now. macOS asks for an administrator's password.", names(&chosen), names(&kept));
        osascript(&format!("display dialog \"{}\" with title \"Uninstall XR Claw\" buttons {{\"Cancel\", \"Uninstall\"}} default button \"Cancel\" cancel button \"Cancel\" with icon caution", applescript_text(&text)))
            .contains("button returned:Uninstall")
    }).await.unwrap_or(false)
}

// Runs the uninstaller through one administrator dialog.
#[tauri::command]
async fn run_uninstall(groups: Vec<String>) -> UninstallRun {
    tauri::async_runtime::spawn_blocking(move || {
        let script = uninstaller();
        let terminal = format!("sudo \"{}\"", script.to_string_lossy());
        let user = output("/usr/bin/id", &["-un"], 2).trim().to_string();
        let Some(command) = uninstall_command(&script, &user, &groups).filter(|_| script.is_file())
            else { return uninstall_run(false, "", &format!("no uninstaller at {}.", script.to_string_lossy()), terminal) };
        let apple = format!("do shell script \"{}\" with administrator privileges without altering line endings", applescript_text(&command));
        match Command::new("/usr/bin/osascript").args(["-e", &apple]).output() {
            Ok(out) => uninstall_run(out.status.success(), &String::from_utf8_lossy(&out.stdout), &String::from_utf8_lossy(&out.stderr), terminal),
            Err(e) => uninstall_run(false, "", &e.to_string(), terminal),
        }
    }).await.unwrap_or_else(|e| uninstall_run(false, "", &e.to_string(), String::new()))
}

// The administrator dialog failed before the uninstaller ran: nothing was removed, the tray keeps running.
#[tauri::command]
async fn show_uninstall_error(error: String) {
    let _ = tauri::async_runtime::spawn_blocking(move || {
        let text = format!("XR Claw was not uninstalled, nothing was removed: {error}\n\nThe services stay paused; Resume all starts them again.");
        osascript(&format!("display dialog \"{}\" with title \"Uninstall XR Claw\" buttons {{\"OK\"}} default button \"OK\" with icon caution", applescript_text(&text)));
    }).await;
}

// What was removed and kept, the headset hint, and on failure what failed and the uninstaller's Terminal command.
#[tauri::command]
async fn show_uninstall_result(ok: bool, removed: Vec<String>, kept: Vec<String>, failed: Vec<String>, command: String) {
    let _ = tauri::async_runtime::spawn_blocking(move || {
        let list = |l: &[String]| l.join(", ");
        let mut text = if ok { format!("XR Claw was removed from this Mac: {ALWAYS_REMOVED}.") }
            else { "The uninstall of XR Claw did not finish.".to_string() };
        if !removed.is_empty() { text += &format!("\n\nAlso removed: {}.", list(&removed)); }
        if !kept.is_empty() { text += &format!("\nKept: {}.", list(&kept)); }
        if !failed.is_empty() { text += &format!("\nFailed: {}.", list(&failed)); }
        if !ok { text += &format!("\n\nTo finish, run in Terminal:\n{command}"); }
        text += &format!("\n\n{HEADSET_HINT}");
        osascript(&format!("display dialog \"{}\" with title \"Uninstall XR Claw\" buttons {{\"OK\"}} default button \"OK\"{}", applescript_text(&text),
            if ok { "" } else { " with icon caution" }));
    }).await;
}

// Switch to … Mode… (#456): native dialogs around tools/switch-mode.sh, which switches the XR Claw Server and the headset together.
// The UI passes only the mode; anything but wifi or cable does nothing.
fn mode_name(to: &str) -> Option<&'static str> {
    match to { "wifi" => Some("Wi-Fi"), "cable" => Some("cable"), _ => None }
}

#[derive(serde::Serialize, Debug, PartialEq)]
struct ModeSwitchRun {
    ok: bool,
    text: String,   // the script's last line: ok, or failed: <step>: <why>
}

// The script's exit and standard output -> ModeSwitchRun. Only its ok line after a clean exit counts as done.
fn mode_switch_result(success: bool, stdout: &str) -> ModeSwitchRun {
    let last = stdout.lines().map(str::trim).filter(|l| !l.is_empty()).last().unwrap_or("the switch did not run.");
    ModeSwitchRun { ok: success && last == "ok", text: last.to_string() }
}

fn mode_switch_confirmation(to: &str) -> Option<String> {
    let name = mode_name(to)?;
    let what = if to == "wifi" {
        "In Wi-Fi mode the XR Claw Server serves the headset over HTTPS on every network this Mac joins, protected by the OpenClaw Server's token."
    } else {
        "In cable mode the XR Claw Server listens on this Mac only; the headset reaches it through the cable."
    };
    Some(format!("Switch the XR Claw Server and the headset to {name} mode?\n\n{what}\n\nThe XR Claw Server restarts, the headset loses its connection to it, and the XR Claw client on the headset stops. macOS may ask for an administrator's password."))
}

fn mode_switch_message(ok: bool, to: &str, text: &str) -> Option<String> {
    let name = mode_name(to)?;
    if ok {
        let cable = if to == "wifi" { " You can unplug the cable." } else { "" };
        return Some(format!("The XR Claw Server and the headset now run in {name} mode.{cable}\n\nOpen the XR Claw client on the headset again."));
    }
    let why = text.strip_prefix("failed: ").unwrap_or(text);
    // The script says so when the XR Claw Server could not switch back either; then nothing claims the old mode.
    let old = if to == "wifi" { "cable" } else { "Wi-Fi" };
    let stays = if why.contains("could not switch back") { String::new() } else { format!("\n\nThe XR Claw Server and the headset stay in {old} mode.") };
    Some(format!("The switch to {name} mode did not finish: {why}{stays}"))
}

#[tauri::command]
async fn confirm_mode_switch(to: String) -> bool {
    let Some(text) = mode_switch_confirmation(&to) else { return false };
    tauri::async_runtime::spawn_blocking(move || {
        osascript(&format!("display dialog \"{}\" with title \"Switch Mode\" buttons {{\"Cancel\", \"Switch\"}} default button \"Switch\" cancel button \"Cancel\"", applescript_text(&text)))
            .contains("button returned:Switch")
    }).await.unwrap_or(false)
}

// Runs the switch without a terminal: xr-claw-autostart.sh asks for root in one administrator dialog (XRCLAW_ADMIN_DIALOG). Room for
// the wait for HTTPS (120 s) and a start of the XR Claw Server.
#[tauri::command]
async fn run_mode_switch(to: String) -> ModeSwitchRun {
    if mode_name(&to).is_none() { return mode_switch_result(false, ""); }
    tauri::async_runtime::spawn_blocking(move || {
        let script = Paths::current().root.join("tools/switch-mode.sh");
        let port = format!("XRCLAW_HTTPS_PORT={}", https_port());
        let (ok, out) = run("/usr/bin/env", &["XRCLAW_ADMIN_DIALOG=1", &port, script.to_str().unwrap_or(""), &to], 420, true);
        mode_switch_result(ok, &out)
    }).await.unwrap_or_else(|_| mode_switch_result(false, ""))
}

#[tauri::command]
async fn show_mode_switch_result(ok: bool, to: String, text: String) {
    let Some(message) = mode_switch_message(ok, &to, &text) else { return };
    let _ = tauri::async_runtime::spawn_blocking(move || {
        osascript(&format!("display dialog \"{}\" with title \"Switch Mode\" buttons {{\"OK\"}} default button \"OK\"{}", applescript_text(&message),
            if ok { "" } else { " with icon caution" }));
    }).await;
}

// Opens XR Claw.app anew once this tray has ended: an Update replaced it while the tray ran (#412).
#[tauri::command]
fn relaunch_app() {
    let Some(app) = this_app() else { return };
    let _ = Command::new("/bin/sh").args(["-c", "sleep 1; exec /usr/bin/open \"$0\""]).arg(app).stdout(Stdio::null()).stderr(Stdio::null()).spawn();
}

#[tauri::command]
fn exit_app(app: tauri::AppHandle) {
    app.exit(0);
}

fn main() {
    tauri::Builder::default()
        // A second launch (a second process, or the Dock/Spotlight reopening this one) only tells the first to flash its icon.
        .plugin(tauri_plugin_single_instance::init(|app, _args, _cwd| { let _ = app.emit("second-launch", ()); }))
        .invoke_handler(tauri::generate_handler![probe, step, app_info, copyright, open_openclaw, open_url, open_log, open_headset_install, choose_headset_apps, open_headset_uninstall, latest_release, download_dmg, open_dmg, ask_download, tell_up_to_date, offer_release_page, choose_uninstall, confirm_uninstall, run_uninstall, show_uninstall_error, show_uninstall_result, confirm_mode_switch, run_mode_switch, show_mode_switch_result, relaunch_app, exit_app])
        .setup(|app| {
            app.set_activation_policy(ActivationPolicy::Accessory);   // no Dock icon
            let handle = app.handle().clone();
            std::thread::spawn(move || loop {
                std::thread::sleep(POLL);
                let _ = handle.emit("tick", ());
            });
            Ok(())
        })
        .build(tauri::generate_context!())
        .expect("XR Claw Tray failed to start")
        .run(|app, event| {
            if let tauri::RunEvent::Reopen { .. } = event { let _ = app.emit("second-launch", ()); }
        });
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_mode_switch_takes_only_the_two_modes() {
        assert_eq!(mode_name("wifi"), Some("Wi-Fi"));
        assert_eq!(mode_name("cable"), Some("cable"));
        assert_eq!(mode_name("wifi; rm -rf ~"), None);
        assert_eq!(mode_name("reverse"), None);
    }

    #[test]
    fn a_mode_switch_succeeds_only_on_its_ok_line() {
        assert_eq!(mode_switch_result(true, "== Headset\n== XR Claw Server\nok\n"), ModeSwitchRun { ok: true, text: "ok".into() });
        assert_eq!(mode_switch_result(false, "== Headset\nfailed: Headset: plug in the headset and allow USB debugging in it.\n"),
            ModeSwitchRun { ok: false, text: "failed: Headset: plug in the headset and allow USB debugging in it.".into() });
        assert_eq!(mode_switch_result(true, "== Headset\n"), ModeSwitchRun { ok: false, text: "== Headset".into() });
        assert_eq!(mode_switch_result(false, ""), ModeSwitchRun { ok: false, text: "the switch did not run.".into() });
    }

    #[test]
    fn the_mode_switch_dialogs_name_the_mode_and_what_follows() {
        let wifi = mode_switch_confirmation("wifi").unwrap();
        assert!(wifi.contains("Wi-Fi mode") && wifi.contains("every network this Mac joins") && wifi.contains("the headset loses its connection"));
        assert!(mode_switch_confirmation("cable").unwrap().contains("cable mode"));
        assert_eq!(mode_switch_confirmation("other"), None);
        let done = mode_switch_message(true, "wifi", "ok").unwrap();
        assert!(done.contains("now run in Wi-Fi mode") && done.contains("Open the XR Claw client on the headset again"));
        let failed = mode_switch_message(false, "wifi", "failed: Wi-Fi address: Connect this Mac to the headset's Wi-Fi first.").unwrap();
        assert!(failed.contains("Wi-Fi address: Connect this Mac to the headset's Wi-Fi first.") && !failed.contains("failed:"));
        assert!(failed.contains("stay in cable mode"));
        let stuck = mode_switch_message(false, "wifi", "failed: XR Claw clients: could not write xrclaw.json of de.hawkiel.xrclaw.dev. The XR Claw Server could not switch back to cable mode.").unwrap();
        assert!(stuck.contains("could not switch back to cable mode") && !stuck.contains("stay in"));
    }

    #[test]
    fn parses_https_port_from_launchagent_plist() {
        let inline = "<dict><key>XRCLAW_HTTPS_PORT</key><string>24443</string></dict>";
        assert_eq!(parse_plist_https_port(inline), Some(24443));
        let multiline = "<dict>\n  <key>XRCLAW_HTTPS_PORT</key>\n  <string>19443</string>\n</dict>";
        assert_eq!(parse_plist_https_port(multiline), Some(19443));
        assert_eq!(parse_plist_https_port("<dict><key>PATH</key><string>/usr/bin</string></dict>"), None);
        assert_eq!(parse_plist_https_port("<key>XRCLAW_HTTPS_PORT</key><string>0</string>"), None);
        assert_eq!(parse_plist_https_port("<key>XRCLAW_HTTPS_PORT</key><string>bad</string>"), None);
    }

    #[test]
    fn parses_valid_ports_only() {
        assert_eq!(parse_port("18443"), Some(18443));
        assert_eq!(parse_port(" 24443\n"), Some(24443));
        assert_eq!(parse_port("0"), None);
        assert_eq!(parse_port("70000"), None);
        assert_eq!(parse_port(""), None);
    }

    #[test]
    fn reads_the_install_folder_only_while_it_holds_xr_claw() {
        let sys = std::env::temp_dir().join(format!("xrclaw-record-{}", std::process::id()));
        let folder = sys.join("server");
        std::fs::create_dir_all(&folder).unwrap();
        let text = format!("v1.2.3\n{}\n/Applications/XR Claw.app\n", folder.display());
        assert_eq!(install_record(&sys), None);
        std::fs::write(sys.join("install"), &text).unwrap();
        assert_eq!(install_record(&sys), None);   // the folder is empty, as after a delete
        std::fs::write(folder.join("xr-claw-autostart.sh"), "").unwrap();
        assert_eq!(install_record(&sys), Some((text, folder)));
        std::fs::remove_dir_all(&sys).unwrap();
    }

    #[test]
    fn the_recorded_folder_is_this_apps_only_when_the_record_names_this_app() {
        let sys = std::env::temp_dir().join(format!("xrclaw-recorded-{}", std::process::id()));
        let folder = sys.join("server");
        std::fs::create_dir_all(&folder).unwrap();
        std::fs::write(folder.join("xr-claw-autostart.sh"), "").unwrap();
        std::fs::write(sys.join("install"), format!("v1.2.3\n{}\n/Applications/XR Claw.app\n", folder.display())).unwrap();
        assert_eq!(recorded_folder(&sys, Path::new("/Applications/XR Claw.app")), Some(folder));
        assert_eq!(recorded_folder(&sys, Path::new("/Users/a/checkout/tray/XR Claw.app")), None);   // a build of its own
        std::fs::remove_dir_all(&sys).unwrap();
        assert_eq!(recorded_folder(&sys, Path::new("/Applications/XR Claw.app")), None);   // nothing installed
    }

    #[test]
    fn resolves_machine_wide_paths_when_installed_and_home_paths_for_dev_checkout() {
        let base = std::env::temp_dir().join(format!("xrclaw-paths-{}", std::process::id()));
        let sys = base.join("sys");
        let server = sys.join("server");
        let dev = base.join("dev");
        std::fs::create_dir_all(&server).unwrap();
        std::fs::create_dir_all(&dev).unwrap();

        let installed = Paths { root: server.clone(), home: "/Users/alice".into(), sys: sys.clone() };
        let checkout = Paths { root: dev.clone(), home: "/Users/alice".into(), sys: sys.clone() };

        assert_eq!(installed.config_dir(), sys.join("config"));
        assert_eq!(installed.data_dir(), sys.join("data"));
        assert_eq!(installed.launchagent_plist(), server.join("de.haw-kiel.xrclaw-server.plist"));

        assert_eq!(checkout.config_dir(), dev.join("UserSettings"));
        assert_eq!(checkout.data_dir(), PathBuf::from("/Users/alice/.xrclaw"));
        assert_eq!(
            checkout.launchagent_plist(),
            PathBuf::from("/Users/alice/Library/LaunchAgents/de.haw-kiel.xrclaw-server.plist")
        );

        std::fs::remove_dir_all(&base).unwrap();
    }

    #[test]
    fn detects_wifi_flag_in_launchagent_plist() {
        let wifi = "<array><string>/opt/xrclaw/xr-claw-autostart.sh</string><string>run</string><string>--wifi</string></array>";
        let cable = "<array><string>/opt/xrclaw/xr-claw-autostart.sh</string><string>run</string></array>";
        assert!(parse_plist_wifi_mode(wifi));
        assert!(!parse_plist_wifi_mode(cable));
    }

    #[test]
    fn reads_curls_last_progress_percentage() {
        assert_eq!(progress_percent("\r######                     12.5%\r##########                 42.3%"), Some(42));
        assert_eq!(progress_percent("\r#################################### 100.0%"), Some(100));
        assert_eq!(progress_percent("\r###"), None);
    }

    #[test]
    fn downloads_only_xr_claw_dmgs_of_the_github_releases() {
        assert_eq!(dmg_name("https://github.com/fwoelk/momo/releases/download/v0.6.0/XRClaw-v0.6.0.dmg"), Some("XRClaw-v0.6.0.dmg"));
        assert_eq!(dmg_name("https://example.com/releases/download/v0.6.0/XRClaw-v0.6.0.dmg"), None);
        assert_eq!(dmg_name("https://github.com/fwoelk/momo/releases/download/v0.6.0/XRClaw-v0.6.0.apk"), None);
        assert_eq!(dmg_name("https://github.com/fwoelk/momo/releases/download/v0.6.0/XRClaw-v0.6\".dmg"), None);
    }

    #[test]
    fn bootstraps_account_before_all_vm_and_gateway_steps() {
        for name in ["vm.start", "vm.stop", "vm.restart", "gateway.start", "gateway.stop", "gateway.restart"] {
            assert!(step_needs_account_bootstrap(name), "expected bootstrap for {name}");
        }
        for name in ["job.start", "job.stop", "hold:gateway", "release:all", "terminal:enable", "unknown"] {
            assert!(!step_needs_account_bootstrap(name), "unexpected bootstrap for {name}");
        }
    }
    #[test]
    fn runs_the_uninstaller_unattended_for_this_account_with_one_flag_per_chosen_group() {
        let script = Path::new("/Library/Application Support/XRClaw/server/uninstall-xr-claw-server.sh");
        let groups = ["vm".to_string(), "voiceprints".to_string(), "rm -rf".to_string()];
        assert_eq!(uninstall_command(script, "alice", &groups).as_deref(),
            Some("'/Library/Application Support/XRClaw/server/uninstall-xr-claw-server.sh' --unattended --from-tray --user alice --vm --voiceprints 2>/dev/null; echo \"exit: $?\""));
        assert_eq!(uninstall_command(script, "alice", &[]).as_deref(),
            Some("'/Library/Application Support/XRClaw/server/uninstall-xr-claw-server.sh' --unattended --from-tray --user alice 2>/dev/null; echo \"exit: $?\""));
        assert_eq!(uninstall_command(script, "al ice", &[]), None);
        assert_eq!(uninstall_command(script, "", &[]), None);
        assert_eq!(uninstall_command(Path::new("/tmp/it's/uninstall-xr-claw-server.sh"), "alice", &[]), None);
    }

    #[test]
    fn the_checklist_groups_are_the_labels_the_uninstaller_prints() {
        let script = include_str!("../../../xr-claw-server-package/uninstall-xr-claw-server.sh");
        for (_, flag, label, _) in UNINSTALL_GROUPS {
            assert!(script.contains(&format!(" \"{label}\" \"$")), "the uninstaller prints no group {label}");
            assert!(script.contains(&format!("{flag})")), "the uninstaller takes no {flag}");
        }
        assert_eq!(group("homebrew"), Some(("homebrew", "--homebrew", "whisper-cpp, uv and caddy", " (other programs may use them)")));
    }

    #[test]
    fn only_an_answer_of_the_uninstaller_counts_as_a_run() {
        let command = "sudo \"/x/uninstall-xr-claw-server.sh\"".to_string();
        let ran = uninstall_run(true, "kept: Speech models\nfailed: whisper-cpp, uv and caddy\nexit: 1\n", "", command.clone());
        assert_eq!(ran, UninstallRun { cancelled: false, ran: true, ok: false, lines: "kept: Speech models\nfailed: whisper-cpp, uv and caddy".into(), error: String::new(), command: command.clone() });
        assert!(uninstall_run(true, "exit: 0\n", "", command.clone()).ok);
        let cancelled = uninstall_run(false, "", "execution error: User canceled. (-128)", command.clone());
        assert!(cancelled.cancelled && !cancelled.ran);
        let refused = uninstall_run(false, "", "execution error: The administrator user name or password was incorrect. (-60007)\n", command.clone());
        assert!(!refused.cancelled && !refused.ran && !refused.ok);
        assert_eq!(refused.error, "The administrator user name or password was incorrect. (-60007)");
        let silent = uninstall_run(true, "", "", command);
        assert!(!silent.cancelled && !silent.ran);
    }

    #[test]
    fn quotes_text_for_applescript() {
        assert_eq!(applescript_text(r#"sudo "/a\b""#), r#"sudo \"/a\\b\""#);
    }
}

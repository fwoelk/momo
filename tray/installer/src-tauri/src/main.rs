// Install XR Claw (#447, ADR 0035): the XR Claw Installer's window. ui/window.mjs holds the model (installer-model.mjs) and draws
// it; this side only runs the installer script that lies in this app's payload: `check` and `install` line by line as events,
// `models` to its end. It holds no install logic. The answers go to the script as variables, never as arguments: one is the API key.
#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

use std::collections::HashMap;
use std::io::{BufRead, BufReader, Read, Write};
use std::os::unix::process::CommandExt;
use std::path::PathBuf;
use std::process::{Child, Command, Stdio};
use std::sync::Mutex;
use std::time::{Duration, Instant};
use tauri::{Emitter, Manager, RunEvent, State, WindowEvent};

// The variables the script gets from the window; any other of these names in this app's environment is dropped. installer-model.test.mjs
// checks that every answer of the model's install is listed here.
const ANSWERS: [&str; 6] =
    ["XRCLAW_MODEL_URL", "XRCLAW_MODEL_API_KEY", "XRCLAW_MODEL", "XRCLAW_LOGIN_ITEM", "XRCLAW_HEADSET", "XRCLAW_ACTION"];

// The script: XRCLAW_INSTALLER_SCRIPT (the fake one, tray/installer/fake/install-xr-claw.sh, to develop the window), else the one in this
// app: Contents/Resources/payload/install-xr-claw.sh.
fn script() -> Option<PathBuf> {
    if let Some(path) = std::env::var_os("XRCLAW_INSTALLER_SCRIPT").filter(|v| !v.is_empty()) {
        return Some(PathBuf::from(path));
    }
    Some(std::env::current_exe().ok()?.ancestors().nth(2)?.join("Resources/payload/install-xr-claw.sh"))
}

// bash runs it, with its output and errors in one stream, in the order printed. macOS blocks a quarantined script that is opened,
// not one that bash reads. A GUI app's PATH lacks Homebrew.
fn command(mode: &str, env: &HashMap<String, String>) -> Option<Command> {
    let script = script()?;
    let path = format!("/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin:{}", std::env::var("PATH").unwrap_or_default());
    let mut cmd = Command::new("/bin/bash");
    cmd.args(["-c", "exec /bin/bash \"$0\" \"$1\" 2>&1"]).arg(script).arg(mode).env("PATH", path).stdin(Stdio::null())
        .stdout(Stdio::piped()).stderr(Stdio::null());
    for name in ANSWERS {
        cmd.env_remove(name);
        if let Some(value) = env.get(name) { cmd.env(name, value); }
    }
    Some(cmd)
}

#[derive(Default)]
struct Running(Mutex<Option<Child>>);

fn runs(child: &mut Child) -> bool { matches!(child.try_wait(), Ok(None)) }

// Stops the process and what it started: it runs in a process group of its own.
fn kill_group(child: &Child) { let _ = Command::new("/bin/kill").args(["-TERM", &format!("-{}", child.id())]).status(); }

#[derive(Clone, serde::Serialize)]
struct Exit { code: i32 }

// Runs `check` or `install`: each line is an "installer-line" event, the end an "installer-exit" event with the exit status (-1 when
// it could not start or was killed). One run at a time. It runs in a process group of its own, so stop reaches what it started.
// Its input stays open for answer_script: the script gives it to the headset step only (#450).
#[tauri::command]
fn run_script(app: tauri::AppHandle, running: State<Running>, mode: String, answers: Option<HashMap<String, String>>) -> bool {
    if mode != "check" && mode != "install" { return false; }
    let mut slot = running.0.lock().unwrap();
    if slot.as_mut().is_some_and(runs) { return false; }
    let Some(mut cmd) = command(&mode, &answers.unwrap_or_default()) else { return false };
    let Ok(mut child) = cmd.stdin(Stdio::piped()).process_group(0).spawn() else {
        let _ = app.emit("installer-exit", Exit { code: -1 });
        return false;
    };
    let stdout = child.stdout.take();
    *slot = Some(child);
    std::thread::spawn(move || {
        if let Some(out) = stdout {
            let mut reader = BufReader::new(out);
            let mut buf = Vec::new();
            while reader.read_until(b'\n', &mut buf).map(|n| n > 0).unwrap_or(false) {
                let text = String::from_utf8_lossy(&buf).trim_end_matches(['\n', '\r']).to_string();
                let _ = app.emit("installer-line", text);
                buf.clear();
            }
        }
        // The output ended: the script ends, too.
        let code = loop {
            let state = app.state::<Running>();
            let mut slot = state.0.lock().unwrap();
            match slot.as_mut().map(|c| c.try_wait()) {
                Some(Ok(Some(status))) => { *slot = None; break status.code().unwrap_or(-1); }
                Some(Ok(None)) => { drop(slot); std::thread::sleep(Duration::from_millis(50)); }
                _ => { *slot = None; break -1; }
            }
        };
        let _ = app.emit("installer-exit", Exit { code });
    });
    true
}

// Stops the script that runs, with what it started.
#[tauri::command]
fn stop_script(running: State<Running>) {
    if let Some(child) = running.0.lock().unwrap().as_ref() { kill_group(child); }
}

// Asks the install that runs to stop at its next safe point (#448): SIGTERM to the script alone, not to its process group, so the
// command that runs ends as it would. The script then reports the step cancelled and exits.
#[tauri::command]
fn cancel_script(running: State<Running>) {
    if let Some(child) = running.0.lock().unwrap().as_ref() {
        let _ = Command::new("/bin/kill").args(["-TERM", &child.id().to_string()]).status();
    }
}

fn script_runs(app: &tauri::AppHandle) -> bool {
    app.state::<Running>().0.lock().unwrap().as_mut().is_some_and(runs)
}

// A line on the input of the script that runs: while the headset step waits, "s" skips it and another line looks again (#450).
#[tauri::command]
fn answer_script(running: State<Running>, text: String) -> bool {
    if text.contains('\n') { return false; }
    let mut slot = running.0.lock().unwrap();
    let Some(input) = slot.as_mut().and_then(|c| c.stdin.as_mut()) else { return false };
    writeln!(input, "{text}").and_then(|_| input.flush()).is_ok()
}

// The models of an endpoint: the output of the script's `models` mode, at most 60 s.
#[tauri::command]
async fn list_models(url: String, key: String) -> String {
    tauri::async_runtime::spawn_blocking(move || {
        let env = HashMap::from([("XRCLAW_MODEL_URL".to_string(), url), ("XRCLAW_MODEL_API_KEY".to_string(), key)]);
        let Some(mut cmd) = command("models", &env) else { return String::new() };
        let Ok(mut child) = cmd.process_group(0).spawn() else { return String::new() };
        let mut out = child.stdout.take();
        let reader = std::thread::spawn(move || {
            let mut text = String::new();
            if let Some(o) = out.as_mut() { let _ = o.read_to_string(&mut text); }
            text
        });
        let start = Instant::now();
        while runs(&mut child) {
            if start.elapsed() > Duration::from_secs(60) {
                kill_group(&child);
                let _ = child.wait();
                return "@@ models failed the endpoint does not answer".to_string();
            }
            std::thread::sleep(Duration::from_millis(50));
        }
        reader.join().unwrap_or_default()
    }).await.unwrap_or_default()
}

// The version of XR Claw this installer carries: its payload's VERSION.
#[tauri::command]
fn version() -> String {
    let file = script().map(|s| s.with_file_name("VERSION"));
    file.and_then(|f| std::fs::read_to_string(f).ok()).unwrap_or_default().trim().to_string()
}

#[tauri::command]
fn exit_app(app: tauri::AppHandle) {
    app.exit(0);
}

fn main() {
    tauri::Builder::default()
        .manage(Running::default())
        .invoke_handler(tauri::generate_handler![run_script, stop_script, cancel_script, answer_script, list_models, version, exit_app])
        // Closing the window or quitting while the script runs: the window's model stops it first and then exits (#448).
        .on_window_event(|window, event| {
            if let WindowEvent::CloseRequested { api, .. } = event {
                if script_runs(window.app_handle()) {
                    api.prevent_close();
                    let _ = window.emit("installer-close", ());
                }
            }
        })
        .build(tauri::generate_context!())
        .expect("Install XR Claw failed to start")
        .run(|app, event| {
            // exit_app ends with a code; Quit has none.
            if let RunEvent::ExitRequested { code: None, api, .. } = event {
                if script_runs(app) {
                    api.prevent_exit();
                    let _ = app.emit("installer-close", ());
                }
            }
        });
}

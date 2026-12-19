// Parsers of the XR Claw Tray probes (#396): the shell runs a command, these turn its output into observation fields.
// Pure, no I/O.

const PORTS = [8080, 8090, 8100, 18789];   // speech-to-text, voice analysis, TTS, SSH tunnel
export const DEFAULT_HTTPS_PORT = 18443;    // Caddy HTTPS reverse proxy in Wi-Fi mode (ADR 0032)

export function serverFromPorts(open, { wifi = false, httpsOpen = false } = {}) {
  const states = PORTS.map(p => Boolean(open[p]));
  if (wifi) states.push(Boolean(httpsOpen));
  const n = states.filter(Boolean).length;
  return n === states.length ? 'running' : n === 0 ? 'stopped' : 'failed';
}

export function httpsPortFromText(text) {
  const s = String(text ?? '').trim();
  if (!/^\d+$/.test(s)) return DEFAULT_HTTPS_PORT;
  const n = Number(s);
  return n >= 1 && n <= 65535 ? n : DEFAULT_HTTPS_PORT;
}

export function httpsUpFromLsof(text, httpsPort = DEFAULT_HTTPS_PORT) {
  const port = httpsPortFromText(httpsPort);
  return new RegExp(`(?:\\*|[\\d.]+|\\[[^\\]]+\\]):${port}\\b`).test(text);
}

// In Wi-Fi mode all four backends stay on 127.0.0.1 and Caddy listens on the HTTPS port (ADR 0032).
// When the LaunchAgent plist configures --wifi, keep reporting Wi-Fi mode even if Caddy crashed so the tray
// surfaces the failed HTTPS proxy rather than silently falling back to Cable mode.
export function modeFromLsof(text, httpsPort = DEFAULT_HTTPS_PORT, configuredMode = '') {
  if (httpsUpFromLsof(text, httpsPort)) return 'wifi';
  if (configuredMode === 'wifi') return 'wifi';
  if (/127\.0\.0\.1:8080\b/.test(text)) return 'cable';
  if (configuredMode === 'cable') return 'cable';
  return 'unknown';
}

// The VM is local when Multipass shows it at the Gateway's host; a stopped VM has no address, so the address seen last
// (~/.xrclaw/multipass-vm) decides, as in start-xr-claw-services.sh.
export function vmFromMultipass(info, gatewayHost, record) {
  const state = /^State:\s*(\S+)/m.exec(info)?.[1];
  const ip = /^IPv4:\s*(\S+)/m.exec(info)?.[1];
  if (!state) return { vmLocal: false };
  const address = ip && ip !== '--' ? ip : record.trim();
  if (address !== gatewayHost) return { vmLocal: false };
  const vm = { Running: 'running', Stopped: 'stopped', Starting: 'starting', Restarting: 'starting' }[state] ?? 'failed';
  return { vmLocal: true, vm, vmIp: address };
}

// `adb shell pm list packages de.hawkiel.xrclaw` -> the apps the tray's Uninstall from Headset offers (#433): each release (oldest
// first), then dev. The release of before #229 (de.hawkiel.xrclaw) and other packages are left out. versions (see
// versionNamesFromDumpsys) gives each its full version as About shows it: a release is listed by it ('v0.5.2-3-gabc1234'), dev as
// 'dev <version>'; an app without one by its plain name ('v0.5.0', 'dev').
export function headsetAppsFromPm(text, versions = {}) {
  const releases = [];
  let dev = false;
  for (const line of text.split('\n')) {
    const id = line.trim().replace(/^package:/, '');
    const m = /^de\.hawkiel\.xrclaw\.v(\d+)_(\d+)_(\d+)$/.exec(id);
    if (m) releases.push({ id, v: m.slice(1).map(Number) });
    else if (id === 'de.hawkiel.xrclaw.dev') dev = true;
  }
  releases.sort((a, b) => a.v[0] - b.v[0] || a.v[1] - b.v[1] || a.v[2] - b.v[2]);
  return [...releases.map(r => versions[r.id] || `v${r.v.join('.')}`),
    ...(dev ? [versions['de.hawkiel.xrclaw.dev'] ? `dev ${versions['de.hawkiel.xrclaw.dev']}` : 'dev'] : [])];
}

// A listed app -> the name the uninstall script takes: 'v0.5.2-3-gabc1234' -> 'v0.5.2', 'dev v0.6.0-1-gabc' -> 'dev'.
export const headsetAppName = label => label.startsWith('dev') ? 'dev' : /^v\d+\.\d+\.\d+/.exec(label)?.[0] ?? '';

// The output of the headset probe, "== <package id>" and then the versionName line of `dumpsys package` for each package, ->
// { id: versionName }. A build sets versionName to the full version of the title bar (#135).
export function versionNamesFromDumpsys(text) {
  const names = {};
  let id = '';
  for (const line of text.split('\n')) {
    const head = /^==\s+(\S+)/.exec(line.trim());
    if (head) id = head[1];
    const name = /^versionName=(\S+)/.exec(line.trim());
    if (name && id) names[id] = name[1];
  }
  return names;
}

export const headsetFromAdb = text => /^\S+\s+device$/m.test(text);

// The probe prints "<HTTP code> <curl exit code>". Any HTTP answer means the Gateway runs. A timeout (curl exit 28, or no output
// because the probe itself ran out of time) says nothing against it: the Gateway is still starting. Anything else, such as the
// tunnel open with nothing behind it, is a failure.
export function gatewayFromCurl(text) {
  const [code, exit] = text.trim().split(/\s+/);
  if (/^[1-5]\d\d$/.test(code)) return 'running';
  return !code || exit === '28' ? 'starting' : 'failed';
}

// The host of the OpenClaw Server's SSH target (user@host[:port]) on the first line of UserSettings/OpenClawSsh.txt.
export const gatewayHostFromSsh = text => /@([^@:/\s]+)/.exec(text.split('\n')[0])?.[1] ?? '';

// GitHub's answer to /repos/fwoelk/momo/releases/latest (ADR 0036) -> { version, dmgUrl, pageUrl }, dmgUrl null when the release
// carries no XRClaw-v*.dmg (v0.5.x). Anything else (no answer, an error, a rate limit) -> null.
export function releaseFromGithub(text) {
  let release;
  try { release = JSON.parse(text); } catch { return null; }
  if (typeof release?.tag_name !== 'string' || typeof release.html_url !== 'string') return null;
  const dmg = (release.assets ?? []).find(a => /^XRClaw-v.*\.dmg$/.test(a?.name ?? ''));
  return { version: release.tag_name, dmgUrl: dmg?.browser_download_url ?? null, pageUrl: release.html_url };
}

// The unattended uninstaller's standard output (#452): one line per optional group, "removed: <group>", "kept: <group>" or
// "failed: <group>" -> the groups of each kind, for the result dialog of Uninstall XR Claw… (#454).
export function uninstallFromOutput(text) {
  const result = { removed: [], kept: [], failed: [] };
  for (const line of text.split('\n')) {
    const m = /^(removed|kept|failed): (.+)$/.exec(line.trim());
    if (m) result[m[1]].push(m[2]);
  }
  return result;
}

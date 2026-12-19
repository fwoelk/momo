// The XR Claw Tray model (#396, ADR 0031): pure, no I/O. Three functions over one state value:
//   reduce(state, action | observation) -> { state, effects }   effects are data that an adapter performs
//   menu(state)  -> rows       { label, dot, disabled, header, separator, submenu, action }
//   icon(state)  -> 'hidden' | 'grey' | 'red' | 'yellow' | 'green'
// Probes turn command output into observations ({ type: 'observe', ... }); the shell turns clicked rows into actions.

const PARTS = ['server', 'gateway', 'vm'];
const noUpdate = { phase: 'idle', version: '', dmgUrl: null, pageUrl: '', percent: 0 };
const noUninstall = { phase: 'idle', groups: [] };
const noModeSwitch = { phase: 'idle', to: '' };
const noHolds = () => ({ gateway: false, vm: false });
const SETTLE = 30;   // observations (about 5 min) a restart may take before a part counts as failed

export const init = (options = {}) => ({
  app: 'off',               // off | on: the tray process; the icon is visible iff on
  paused: false,
  loginItem: true,          // System Settings > Login Items (ADR 0031)
  jobInstalled: true,       // xr-claw-autostart.sh enable done once
  mode: 'wifi',             // wifi | cable | unknown
  httpsPort: 18443,         // Caddy HTTPS reverse proxy port in Wi-Fi mode (ADR 0032)
  httpsUp: null,            // true | false | null (unknown): whether Caddy answers on httpsPort
  address: '',
  vmLocal: true,            // false: a remote OpenClaw Server, no VM
  vmName: 'openclaw',
  vmIp: '',
  server: 'stopped',        // running | starting | stopped | failed
  owner: null,              // tray | outside | null
  gateway: 'unknown',       // as server, plus unknown: known only through the tunnel while the server runs
  vm: 'stopped',            // as server, plus none (remote)
  held: noHolds(),
  headset: false,
  apk: false,               // the install folder holds the XR Claw Installer's headset script and APK (#433)
  settling: 0,              // observations left in which a restarted part may still look failed
  dipped: false,            // while settling: a part was seen not running, so running again ends it
  version: options.version ?? '',
  copyright: options.copyright ?? '',   // the line of NOTICE
  update: noUpdate,         // Check for Updates (#453): phase idle | checking | asking | downloading, the release found, percent
  recorded: Boolean(options.installed),   // an installation is recorded: only then is there something to uninstall (#454)
  uninstall: noUninstall,   // Uninstall XR Claw… (#454): phase idle | choosing | confirming | running, the groups chosen
  modeSwitch: noModeSwitch, // Switch to … Mode… (#456): phase idle | confirming | switching, the mode switched to (wifi | cable)
});

const GITHUB = 'https://github.com/fwoelk/momo';   // the snapshot of main (docs/agents/publish-github.md)
const RELEASES = `${GITHUB}/releases/latest`;      // offered when the check itself fails (ADR 0036)

// Compares two versions by their leading vX.Y.Z (1, 0 or -1). A pre-release ('v0.6.0-rc1…', 'v0.6.0-beta1…') and a 'vX.Y.dev…' build rank
// below the release; a build after a release ('v0.6.0-3-gabc1234[-dirty]', 'dev v0.6.0-…', git describe) ranks equal to it, so it
// is not offered that release again (#451 story 7). No leading vX.Y ranks below every version.
export function compareVersions(a, b) {
  const rank = v => {
    const m = /^(?:dev )?v(\d+)\.(\d+)(?:\.(\d+))?(.*)$/.exec(String(v ?? '').trim());
    if (!m) return [-1, 0, 0, 0];
    return [Number(m[1]), Number(m[2]), Number(m[3] ?? 0), m[3] !== undefined && !/^-(?!dirty$)[a-z]/i.test(m[4]) ? 1 : 0];
  };
  const [x, y] = [rank(a), rank(b)];
  for (let i = 0; i < x.length; i++) if (x[i] !== y[i]) return x[i] > y[i] ? 1 : -1;
  return 0;
}

const outside = s => s.app === 'on' && s.server === 'running' && s.owner === 'outside';
const gatewayUp = s => s.app === 'on' && !s.paused && s.gateway === 'running' && s.server === 'running';
const none = s => ({ state: s, effects: [] });
const run = (s, command) => ({ state: s, effects: [{ type: 'run', command }] });

function startAll(s) {
  return { ...s, paused: false, server: 'starting', owner: 'tray', gateway: 'starting',
    vm: s.vmLocal ? 'starting' : 'none', held: noHolds() };
}
function stopAll(s) {
  return { ...s, server: 'stopped', owner: null, gateway: 'stopped', vm: s.vmLocal ? 'stopped' : 'none' };
}

function launch(s, bundle) {
  // bundle: the version of XR Claw.app on disk; another one than this tray's means the app was replaced while it runs (#412). It is
  // opened anew, so macOS checks it.
  if (bundle && bundle !== s.version) return { state: s, effects: [{ type: 'relaunch' }, { type: 'exit' }] };
  if (s.app === 'on') return { state: s, effects: [{ type: 'flash' }] };   // a second launch never changes anything
  const on = { ...s, app: 'on' };
  if (!s.jobInstalled) return { state: on, effects: [{ type: 'openTerminal', command: 'enable' }] };
  if (s.server === 'running' && s.owner === 'outside') return none(on);    // adopt a server started by hand
  return run(startAll(on), 'server.start');
}

function control(s, { type, part }) {
  if (s.app !== 'on' || s.paused) return none(s);
  const command = `${part}.${type}`;
  if (part === 'server') {
    if (outside(s)) return none(s);
    if (type === 'stop') return run({ ...s, server: 'stopped', owner: null, gateway: 'unknown' }, command);
    return run({ ...s, settling: SETTLE, dipped: type === 'start' && s.server !== 'running', server: 'starting', owner: 'tray', held: noHolds(),   // a fresh start clears every hold
      gateway: 'starting', vm: s.vmLocal ? 'starting' : 'none' }, command);
  }
  if (part === 'gateway') {
    if (type === 'stop') return run({ ...s, gateway: 'stopped', held: { ...s.held, gateway: true } }, command);
    if (s.vm === 'stopped') return none(s);       // the VM must run first
    return run({ ...s, settling: SETTLE, dipped: false, gateway: 'starting', held: { ...s.held, gateway: false } }, command);
  }
  if (!s.vmLocal) return none(s);
  if (type === 'stop') return run({ ...s, vm: 'stopped', gateway: 'stopped', held: { gateway: true, vm: true } }, command);
  return run({ ...s, settling: SETTLE, dipped: false, vm: 'starting', held: { ...s.held, vm: false } }, command);
}

function observe(s, observed) {
  const o = { ...observed };
  const n = { ...s };
  for (const k of ['mode', 'httpsPort', 'httpsUp', 'address', 'vmLocal', 'vmName', 'vmIp', 'headset', 'apk', 'jobInstalled']) if (k in o) n[k] = o[k];
  // A server the tray just started shows no open ports for a while: that is still starting, and still the tray's.
  const booting = o.server === 'stopped' && s.server === 'starting' && s.owner === 'tray';
  if (booting) {
    delete o.gateway;
  } else if ('server' in o) {
    n.server = o.server;
    if (o.server === 'stopped') n.owner = null;
    else if (o.jobLoaded) n.owner = 'tray';   // the launchd job is what the tray starts and stops (ADR 0031)
    else if (!n.owner) n.owner = 'outside';
  }
  if ('gateway' in o) n.gateway = o.gateway;
  if ('vm' in o) n.vm = o.vm;
  if (!n.vmLocal) n.vm = 'none';
  else if (n.vm === 'none') n.vm = 'stopped';
  if (s.settling && 'server' in o) {   // after a start/restart the VM, tunnel and Gateway need a while to come back
    const up = PARTS.every(p => n[p] === 'running' || n[p] === 'none');
    n.dipped = s.dipped || !up;
    n.settling = up && n.dipped ? 0 : s.settling - 1;   // all up before anything went down: the restart is yet to bite
    if (n.settling) for (const p of PARTS) if (n[p] === 'failed') n[p] = 'starting';
  }
  if (!booting && n.server !== 'running' && n.server !== 'starting') n.gateway = 'unknown';   // only the tunnel tells
  return n;
}

function openLog(s, which) {
  if (s.app !== 'on' || s.paused) return none(s);
  const effect = { server: { type: 'openConsole', log: 'server' }, gateway: { type: 'openTerminal', command: 'log.gateway' },
    headset: { type: 'openTerminal', command: 'log.headset' } }[which];
  const available = which === 'server' || (which === 'gateway' ? gatewayUp(s) : s.headset);
  return effect && available ? { state: s, effects: [effect] } : none(s);
}

// Check for Updates (#453, ADR 0036), on demand only: the latest GitHub release against this tray's own version. The update itself
// is the XR Claw Installer's, in the DMG this opens.
function releaseFound(s, r) {
  const idle = { ...s, update: noUpdate };
  if (!r) return { state: idle, effects: [{ type: 'offerReleasePage', reason: 'check', url: RELEASES }] };
  if (compareVersions(r.version, s.version) <= 0) return { state: idle, effects: [{ type: 'tellUpToDate', version: s.version }] };
  if (!r.dmgUrl) return { state: idle, effects: [{ type: 'offerReleasePage', reason: 'noDmg', version: r.version, url: r.pageUrl }] };
  return { state: { ...s, update: { ...noUpdate, phase: 'asking', ...r } }, effects: [{ type: 'askDownload', version: r.version }] };
}

// Uninstall XR Claw… (#454, #451): checklist, confirmation, then the services stop as Pause all stops them and the machine-wide
// uninstaller runs unattended with the chosen groups behind one administrator dialog. Its result shows, then the tray quits. A
// cancel at any dialog removes nothing, and so does an administrator dialog that fails before the uninstaller runs (its error
// shows); after the administrator dialog the services stay paused.
const uninstallAt = (s, phase, groups = s.uninstall.groups) => ({ ...s, uninstall: { phase, groups } });
function uninstallConfirmed(s) {
  const paused = reduce(uninstallAt(s, 'running'), { type: 'pauseAll' });
  return { state: paused.state, effects: [...paused.effects, { type: 'runUninstall', groups: s.uninstall.groups }] };
}
function uninstallDone(s, { type, ...result }) {
  return { state: { ...s, app: 'off', paused: false, uninstall: noUninstall }, effects: [{ type: 'showUninstallResult', ...result }, { type: 'exit' }] };
}

// Switch to … Mode… (#456): with the headset plugged in, tools/switch-mode.sh switches the XR Claw Server and the headset together,
// after a confirmation. The XR Claw Server restarts meanwhile. In cable mode each plug-in of the headset maps its ports again.
const canSwitchMode = s => s.app === 'on' && !s.paused && !outside(s) && s.headset && s.modeSwitch.phase === 'idle';
const switchAt = (s, phase, to = s.modeSwitch.to) => ({ ...s, modeSwitch: { phase, to } });
function switchConfirmed(s) {
  const restarting = { ...s, settling: SETTLE, dipped: false, server: 'starting', owner: 'tray', gateway: 'starting', vm: s.vmLocal ? 'starting' : 'none' };
  return { state: switchAt(restarting, 'switching'), effects: [{ type: 'runModeSwitch', to: s.modeSwitch.to }] };
}
function observed(s, o) {
  const n = observe(s, o);
  const plugged = !s.headset && n.headset && n.mode === 'cable';
  return { state: n, effects: plugged ? [{ type: 'run', command: 'headset.reverse' }] : [] };
}

const canInstallHeadset = s => s.app === 'on' && !s.paused && s.mode === 'wifi' && s.apk;
const canUninstallHeadset = s => s.app === 'on' && !s.paused && s.headset;

export function reduce(s, a) {
  switch (a.type) {
    case 'launch': return launch(s, a.bundle);
    case 'login': return s.loginItem ? launch(s) : none(s);
    case 'quit':
      if (s.app !== 'on') return none(s);
      if (outside(s) || s.paused) return { state: { ...s, app: 'off', paused: false }, effects: [{ type: 'exit' }] };
      return { state: { ...stopAll(s), app: 'off', paused: false }, effects: [{ type: 'run', command: 'stop' }, { type: 'exit' }] };
    case 'pauseAll':
      if (s.app !== 'on' || s.paused || outside(s)) return none(s);
      return run({ ...stopAll(s), paused: true }, 'pause');
    case 'resumeAll':
      if (s.app !== 'on' || !s.paused) return none(s);
      return run({ ...startAll(s), settling: SETTLE, dipped: true }, 'resume');
    case 'start': case 'stop': case 'restart': return control(s, a);
    case 'openOpenClaw': return gatewayUp(s) ? { state: s, effects: [{ type: 'openOpenClaw' }] } : none(s);
    case 'openLog': return openLog(s, a.which);
    case 'installHeadset': return canInstallHeadset(s) ? { state: s, effects: [{ type: 'installHeadset' }] } : none(s);
    case 'uninstallHeadset': return canUninstallHeadset(s) ? { state: s, effects: [{ type: 'uninstallHeadset' }] } : none(s);
    case 'openAbout': return { state: s, effects: [{ type: 'openUrl', url: GITHUB }] };
    case 'checkUpdate':
      return s.update.phase === 'idle' ? { state: { ...s, update: { ...noUpdate, phase: 'checking' } }, effects: [{ type: 'fetchLatestRelease' }] } : none(s);
    case 'release': return s.update.phase === 'checking' ? releaseFound(s, a.release) : none(s);
    case 'download':
      return s.update.phase === 'asking'
        ? { state: { ...s, update: { ...s.update, phase: 'downloading', percent: 0 } }, effects: [{ type: 'downloadDmg', version: s.update.version, url: s.update.dmgUrl }] }
        : none(s);
    case 'cancelDownload': return none(s.update.phase === 'asking' ? { ...s, update: noUpdate } : s);
    case 'downloadProgress': return none(s.update.phase === 'downloading' ? { ...s, update: { ...s.update, percent: a.percent } } : s);
    case 'downloadDone': return s.update.phase === 'downloading' ? { state: { ...s, update: noUpdate }, effects: [{ type: 'openDmg', path: a.path }] } : none(s);
    case 'downloadFailed':
      return s.update.phase === 'downloading'
        ? { state: { ...s, update: noUpdate }, effects: [{ type: 'offerReleasePage', reason: 'download', version: s.update.version, url: s.update.pageUrl }] }
        : none(s);
    case 'uninstall':
      return s.recorded && s.uninstall.phase === 'idle' ? { state: uninstallAt(s, 'choosing', []), effects: [{ type: 'chooseUninstall' }] } : none(s);
    case 'uninstallChosen':
      return s.uninstall.phase === 'choosing' ? { state: uninstallAt(s, 'confirming', a.groups), effects: [{ type: 'confirmUninstall', groups: a.groups }] } : none(s);
    case 'uninstallConfirmed': return s.uninstall.phase === 'confirming' ? uninstallConfirmed(s) : none(s);
    case 'uninstallCancelled': return none(s.uninstall.phase === 'idle' ? s : { ...s, uninstall: noUninstall });
    case 'uninstallRefused':
      return s.uninstall.phase === 'running' ? { state: { ...s, uninstall: noUninstall }, effects: [{ type: 'showUninstallError', error: a.error }] } : none(s);
    case 'uninstallDone': return s.uninstall.phase === 'running' ? uninstallDone(s, a) : none(s);
    case 'switchMode':
      return canSwitchMode(s) ? { state: switchAt(s, 'confirming', a.to), effects: [{ type: 'confirmModeSwitch', to: a.to }] } : none(s);
    case 'switchConfirmed': return s.modeSwitch.phase === 'confirming' ? switchConfirmed(s) : none(s);
    case 'switchCancelled': return none(s.modeSwitch.phase === 'confirming' ? { ...s, modeSwitch: noModeSwitch } : s);
    case 'switchDone':
      return s.modeSwitch.phase === 'switching'
        ? { state: { ...s, modeSwitch: noModeSwitch }, effects: [{ type: 'showModeSwitchResult', ok: a.ok, to: s.modeSwitch.to, text: a.text }] }
        : none(s);
    case 'menuOpened': return { state: s, effects: [{ type: 'refresh' }] };
    case 'observe': return observed(s, a);
    default: return none(s);
  }
}

// The fixed steps an adapter performs for a `run` effect (#398), in order. Each is one entry of the shell's allowlist:
// job.start|stop (xr-claw-autostart.sh), gateway.start|stop|restart (systemctl over the tunnel), vm.start|stop|restart (multipass),
// hold:<part> and release:<part|all> (the marker files of #397), terminal:enable. Anything else plans nothing.
// A stop of the Gateway or VM writes its marker first, so the supervisor never revives it. Pause and Quit hold both parts only
// while they stop them, since the supervisor ends with the job.
export function plan(command, s) {
  const vmStop = s.vmLocal ? ['vm.stop'] : [];
  const vmStart = s.vmLocal ? ['vm.start'] : [];
  // Mirror startup (1. VM -> 2. Gateway -> 3. XR Claw services) on shutdown (3 -> 2 -> 1).
  const stopBoth = ['hold:gateway', ...(s.vmLocal ? ['hold:vm'] : []), 'job.stop', 'gateway.stop', ...vmStop, 'release:all'];
  // Enforce logical startup order: 1. VM (when local), 2. Gateway, 3. XR Claw services.
  const startOrdered = ['release:all', ...vmStart, 'gateway.start', 'job.start'];
  const steps = {
    'server.start': startOrdered,
    'server.stop': ['job.stop'],
    'server.restart': ['job.stop', ...startOrdered],
    'gateway.stop': ['hold:gateway', 'gateway.stop'],
    'gateway.start': ['release:gateway', 'gateway.start'],
    'gateway.restart': ['release:gateway', 'gateway.restart'],
    'vm.stop': ['hold:gateway', 'hold:vm', 'vm.stop'],
    'vm.start': ['release:vm', 'vm.start'],
    'vm.restart': ['release:vm', 'vm.restart'],
    pause: stopBoth, stop: stopBoth,
    resume: startOrdered,
    enable: ['terminal:enable'],
    'headset.reverse': ['headset.reverse'],
  };
  return Object.hasOwn(steps, command) ? steps[command] : [];
}

export function icon(s) {
  if (s.app === 'off') return 'hidden';
  if (s.paused) return 'grey';
  const states = PARTS.map(p => s[p]).filter(x => x !== 'none');
  if (states.includes('failed')) return 'red';
  if (states.some(x => x !== 'running')) return 'yellow';
  return 'green';
}

const DOT = { running: 'green', starting: 'yellow', stopped: 'grey', unknown: 'grey', failed: 'red', none: 'grey' };
const WORD = { running: 'running', starting: 'starting', stopped: 'stopped', unknown: 'unknown (XR Claw Server not running)',
  failed: 'failed - restarting', none: 'none' };
const sep = { separator: true };
const info = label => ({ label, disabled: true });

const MODE_NAME = { wifi: 'Wi-Fi', cable: 'Cable' };
function modeEntry(s, ctrl) {
  const { phase, to } = s.modeSwitch;
  if (phase === 'switching') return info(`Switching to ${to === 'wifi' ? 'Wi-Fi' : 'cable'} mode…`);
  const other = s.mode === 'wifi' ? 'cable' : 'wifi';
  const label = `Switch to ${MODE_NAME[other]} Mode…${s.headset ? '' : ' (plug in headset to activate)'}`;
  return { label, disabled: !ctrl || !s.headset || phase !== 'idle', action: { type: 'switchMode', to: other } };
}

const updateEntry = u =>
  u.phase === 'downloading' ? info(`Downloading ${u.version}… ${u.percent}%`)
    : u.phase === 'checking' ? info('Checking for Updates…')
      : { label: 'Check for Updates…', disabled: u.phase !== 'idle', action: { type: 'checkUpdate' } };

export function menu(s) {
  const paused = s.paused;
  const ctrl = !paused && !outside(s);
  const why = outside(s) ? 'started outside the tray' : '';
  const part = (label, key, details, tail = []) => {
    const st = s[key];
    const held = key !== 'server' && s.held[key];
    const control = (name, off) => ({ label: name, disabled: !ctrl || off, action: { type: name.toLowerCase(), part: key } });
    const submenu = [...details.map(info), sep,
      control('Start', st === 'running' || st === 'starting'), control('Stop', st === 'stopped' || st === 'unknown'),
      control('Restart', st === 'stopped' || st === 'unknown'), ...(tail.length ? [sep, ...tail] : [])];
    if (why) submenu.push(sep, info(`(${why})`));
    return { label: `${label} - ${WORD[st]}${held ? ' (held)' : ''}`, dot: DOT[st], indent: true, submenu, disabled: paused };
  };
  const gatewayUp = s.gateway === 'running' && s.server === 'running';
  const httpsPort = s.httpsPort || 18443;
  const addr = s.address || (s.mode === 'cable' ? '127.0.0.1' : 'unknown');
  const mode = s.mode === 'wifi' ? `Wi-Fi (HTTPS :${httpsPort})` : s.mode === 'cable' ? 'Cable (loopback only)' : 'unknown';
  const proxyLine = s.httpsUp === false && s.server !== 'stopped'
    ? `HTTPS proxy (Caddy) :${httpsPort} - down (restarting)`
    : `HTTPS proxy (Caddy) :${httpsPort}`;
  const serverDetails = s.mode === 'wifi'
    ? [`Mode: ${mode}`, `Address: ${addr}`, proxyLine,
      'Speech-to-text :8080 (127.0.0.1)', 'Voice analysis :8090 (127.0.0.1)', 'TTS :8100 (127.0.0.1)', 'SSH tunnel :18789 (127.0.0.1)']
    : [`Mode: ${mode}`, `Address: ${addr}`,
      'Speech-to-text :8080', 'Voice analysis :8090', 'TTS :8100', 'SSH tunnel :18789'];
  const log = (which, off = false, label = 'Open Log') => ({ label, disabled: off, action: { type: 'openLog', which } });
  return [
    { label: paused ? 'XR Claw - paused' : 'XR Claw', header: true, disabled: true },
    part('XR Claw Server', 'server', serverDetails, [log('server')]),
    { label: 'OpenClaw Server', header: true, disabled: true },
    part('OpenClaw', 'gateway', ['Address: 127.0.0.1:18789 (via tunnel)', 'Service: openclaw-gateway'], [
      { label: 'Open in Browser', disabled: !gatewayUp, action: { type: 'openOpenClaw' } }, sep, log('gateway', !gatewayUp)]),
    s.vmLocal
      ? part('VM', 'vm', [`Multipass: ${s.vmName}`, `IP: ${s.vmIp || 'unknown'}`])
      : { label: 'VM - none (remote server)', dot: 'grey', indent: true, disabled: true },
    sep,
    { label: 'Headset', disabled: paused, submenu: [
      { label: 'Install on Headset…', disabled: s.mode !== 'wifi' || !s.apk, action: { type: 'installHeadset' } },
      { label: 'Uninstall from Headset…', disabled: !s.headset, action: { type: 'uninstallHeadset' } },
      sep, log('headset', !s.headset, 'Open Log…')] },
    sep,
    modeEntry(s, ctrl),
    sep,
    paused ? { label: 'Resume all', disabled: false, action: { type: 'resumeAll' } }
      : { label: 'Pause all', disabled: outside(s), action: { type: 'pauseAll' } },
    sep,
    { label: 'About XR Claw', submenu: [info(`XR Claw ${s.version}`.trim()),
      { label: 'GitHub: fwoelk/momo', action: { type: 'openAbout' } }, info(s.copyright),
      sep, updateEntry(s.update),
      { label: 'Uninstall XR Claw…', disabled: !s.recorded || s.uninstall.phase !== 'idle', action: { type: 'uninstall' } }] },
    sep,
    { label: 'Quit XR Claw', disabled: false, action: { type: 'quit' } },
  ];
}

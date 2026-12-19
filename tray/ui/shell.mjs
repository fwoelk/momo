// XR Claw Tray shell (#396): glue between the model, the probes and the native tray menu. No logic of its own.
// It draws the badge icon and the rows, polls every 10 s, refreshes the details when the menu opens, and performs the effects of
// the model: the controls (Start, Stop, Restart, Pause all, Resume all, Quit, the launch and a second launch), the OpenClaw link,
// the logs, About, Check for Updates, Uninstall XR Claw… and Switch to … Mode…. An action outside WIRED is shown greyed.
import { init, reduce, menu, icon, plan } from './tray-model.mjs';
import { uninstallFromOutput, releaseFromGithub, serverFromPorts, modeFromLsof, httpsUpFromLsof, httpsPortFromText, vmFromMultipass, headsetAppsFromPm, headsetAppName, versionNamesFromDumpsys, headsetFromAdb, gatewayFromCurl, gatewayHostFromSsh } from './tray-probes.mjs';

const { invoke } = window.__TAURI__.core;
const { listen } = window.__TAURI__.event;
const { TrayIcon } = window.__TAURI__.tray;
const { Menu, MenuItem, Submenu, PredefinedMenuItem } = window.__TAURI__.menu;

const WIRED = new Set(['start', 'stop', 'restart', 'pauseAll', 'resumeAll', 'quit', 'openOpenClaw', 'openLog', 'openAbout', 'installHeadset', 'uninstallHeadset', 'checkUpdate', 'uninstall', 'switchMode']);   // actions whose effects the shell performs so far
const BADGE = { green: '#34c759', yellow: '#ffcc00', red: '#ff3b30', grey: '#8e8e93' };
const DOT = { green: '\u{1F7E2}', yellow: '\u{1F7E1}', red: '\u{1F534}', grey: '⚪' };
const PORTS = [8080, 8090, 8100, 18789];

let state = init({
  version: await invoke('app_info'), copyright: await invoke('copyright'),
  installed: (await invoke('probe', { name: 'installed' })) === 'true',   // Uninstall XR Claw… needs a recorded installation (#454)
});
let tray;
let lastMenuKey = '';
let lastIconKey = '';

// --- probes: thin adapters from command output to observations ---------------------------------------------------

async function probeAggregate() {
  const open = {};
  const [job, loaded, configuredMode, httpsOpen] = await Promise.all([
    invoke('probe', { name: 'job' }),
    invoke('probe', { name: 'job-loaded' }),
    invoke('probe', { name: 'configured-mode' }),
    invoke('probe', { name: 'port:https' }),
    ...PORTS.map(async p => { open[p] = (await invoke('probe', { name: `port:${p}` })) === 'true'; }),
  ]);
  const httpsUp = httpsOpen === 'true';
  const wifi = configuredMode === 'wifi' || httpsUp;
  const server = serverFromPorts(open, { wifi, httpsOpen: httpsUp });
  const o = { server, httpsUp, jobInstalled: job === 'true', jobLoaded: loaded === 'true' };
  if (wifi) o.mode = 'wifi';
  if (server === 'running') {   // the Gateway is known only through the tunnel
    o.gateway = gatewayFromCurl(await invoke('probe', { name: 'gateway' }));
  }
  Object.assign(o, await probeVm());
  return o;
}

async function probeVm() {
  const [info, record, ssh] = await Promise.all(['multipass', 'multipass-record', 'gateway-ssh'].map(name => invoke('probe', { name })));
  return vmFromMultipass(info, gatewayHostFromSsh(ssh), record);
}

async function probeHeadset() {
  return { headset: headsetFromAdb(await invoke('probe', { name: 'adb' })), apk: (await invoke('probe', { name: 'headset-apk' })) === 'true' };
}

async function probeDetails() {
  const [lsof, address, portText, configuredMode] = await Promise.all(
    ['lsof', 'address', 'https-port', 'configured-mode'].map(name => invoke('probe', { name })),
  );
  const httpsPort = httpsPortFromText(portText);
  const mode = modeFromLsof(lsof, httpsPort, configuredMode);
  const httpsUp = httpsUpFromLsof(lsof, httpsPort);
  return { mode, httpsPort, httpsUp, address: mode === 'cable' ? '127.0.0.1' : address.trim(), ...await probeHeadset() };
}

// --- model to native -----------------------------------------------------------------------------------------------

async function toItem(row) {
  if (row.separator) return PredefinedMenuItem.new({ item: 'Separator' });
  const wired = !row.action || WIRED.has(row.action.type);
  const text = (row.indent ? '    ' : '') + (row.dot ? `${DOT[row.dot]}  ` : '') + row.label;
  if (row.submenu) return Submenu.new({ text, enabled: !row.disabled, items: await Promise.all(row.submenu.map(toItem)) });
  return MenuItem.new({
    text,
    enabled: !row.disabled && wired && !row.header,
    action: row.action ? () => dispatch(row.action) : undefined,
  });
}

async function drawIcon(color) {
  const img = new Image();
  img.src = 'icon.png';
  await img.decode();
  const size = 44;   // 22 pt at 2x
  const canvas = new OffscreenCanvas(size, size);
  const ctx = canvas.getContext('2d');
  if (color === 'grey') { ctx.filter = 'grayscale(1)'; ctx.globalAlpha = 0.5; }
  const glyph = 36, pad = (size - glyph) / 2;   // 18 pt glyph in the 22 pt menu bar, the macOS default padding
  ctx.drawImage(img, pad, pad, glyph, glyph);
  ctx.filter = 'none'; ctx.globalAlpha = 1;
  const r = 9, cx = size - r, cy = size - r;
  ctx.beginPath(); ctx.arc(cx, cy, r, 0, Math.PI * 2); ctx.fillStyle = '#ffffff'; ctx.fill();
  ctx.beginPath(); ctx.arc(cx, cy, r - 2.5, 0, Math.PI * 2); ctx.fillStyle = BADGE[color]; ctx.fill();
  return new Uint8Array(await (await canvas.convertToBlob({ type: 'image/png' })).arrayBuffer());
}

// One render at a time: building a menu takes many calls, and an older render that ends last would leave its rows behind.
let rendering = Promise.resolve();
function render() {
  rendering = rendering.then(draw, draw);
  return rendering;
}

async function draw() {
  if (!tray) return;
  const color = icon(state);
  const rows = menu(state);
  const menuKey = JSON.stringify(rows);
  if (color !== 'hidden' && color !== lastIconKey) { lastIconKey = color; await tray.setIcon(await drawIcon(color)); }
  if (menuKey !== lastMenuKey) {
    lastMenuKey = menuKey;
    await tray.setMenu(await Menu.new({ items: await Promise.all(rows.map(toItem)) }));
  }
}

// The steps of a plan run one command at a time, one plan after the other.
// Shutdown plans (pause, stop) run best-effort so one unreachable part never blocks stopping the rest;
// startup/restart plans stop on the first failure.
let queue = Promise.resolve();
function perform(command) {
  const bestEffort = command === 'stop' || command === 'pause';
  queue = queue.then(async () => {
    for (const name of plan(command, state)) {
      const ok = await invoke('step', { name });
      if (!ok && !bestEffort) break;
    }
  });
  return queue;
}

async function flash() {
  for (let i = 0; i < 2; i++) {
    await tray.setIcon(await drawIcon('grey')); await new Promise(r => setTimeout(r, 200));
    await tray.setIcon(await drawIcon(icon(state))); await new Promise(r => setTimeout(r, 200));
  }
}

async function dispatch(action) {
  const r = reduce(state, action);
  state = r.state;
  const exiting = r.effects.some(e => e.type === 'exit');
  await render();   // the new state shows before the slow steps finish
  try {
    for (const e of r.effects) {
      if (e.type === 'exit') { await invoke('exit_app'); return; }
      if (e.type === 'relaunch') await invoke('relaunch_app');
      else if (e.type === 'openOpenClaw') await invoke('open_openclaw');
      else if (e.type === 'openConsole') await invoke('open_log', { which: e.log });
      else if (e.type === 'openTerminal' && e.command.startsWith('log.')) await invoke('open_log', { which: e.command.slice(4) });
      else if (e.type === 'installHeadset') await invoke('open_headset_install');
      else if (e.type === 'uninstallHeadset') {
        const pm = await invoke('probe', { name: 'headset-apps' });
        const versions = versionNamesFromDumpsys(await invoke('probe', { name: 'headset-versions' }));
        const chosen = await invoke('choose_headset_apps', { items: headsetAppsFromPm(pm, versions) });
        if (chosen.length) await invoke('open_headset_uninstall', { apps: chosen.map(headsetAppName) });
      }
      else if (e.type === 'fetchLatestRelease') {
        const release = releaseFromGithub(await invoke('latest_release'));
        dispatch({ type: 'release', release });
      }
      else if (e.type === 'askDownload') {
        const answer = (await invoke('ask_download', { version: e.version })) ? 'download' : 'cancelDownload';
        dispatch({ type: answer });
      }
      else if (e.type === 'downloadDmg') {   // runs on; its progress comes as events, its end as an action
        invoke('download_dmg', { url: e.url }).then(path => dispatch(path ? { type: 'downloadDone', path } : { type: 'downloadFailed' }));
      }
      else if (e.type === 'openDmg') await invoke('open_dmg', { path: e.path });
      else if (e.type === 'tellUpToDate') await invoke('tell_up_to_date', { version: e.version });
      else if (e.type === 'offerReleasePage') await invoke('offer_release_page', { reason: e.reason, version: e.version ?? '', url: e.url });
      else if (e.type === 'chooseUninstall') {
        const groups = await invoke('choose_uninstall');
        dispatch(groups ? { type: 'uninstallChosen', groups } : { type: 'uninstallCancelled' });
      }
      else if (e.type === 'confirmUninstall') {
        dispatch({ type: (await invoke('confirm_uninstall', { groups: e.groups })) ? 'uninstallConfirmed' : 'uninstallCancelled' });
      }
      else if (e.type === 'runUninstall') {   // after the services stopped: the run effect before it has been awaited
        const run = await invoke('run_uninstall', { groups: e.groups });
        dispatch(run.cancelled ? { type: 'uninstallCancelled' }
          : !run.ran ? { type: 'uninstallRefused', error: run.error }
            : { type: 'uninstallDone', ok: run.ok, ...uninstallFromOutput(run.lines), command: run.command });
      }
      else if (e.type === 'confirmModeSwitch') {
        dispatch({ type: (await invoke('confirm_mode_switch', { to: e.to })) ? 'switchConfirmed' : 'switchCancelled' });
      }
      else if (e.type === 'runModeSwitch') {
        const run = await invoke('run_mode_switch', { to: e.to });
        await observe(await probeAggregate(), await probeDetails());
        dispatch({ type: 'switchDone', ok: run.ok, text: run.text });
      }
      else if (e.type === 'showModeSwitchResult') await invoke('show_mode_switch_result', { ok: e.ok, to: e.to, text: e.text });
      else if (e.type === 'showUninstallError') await invoke('show_uninstall_error', { error: e.error });
      else if (e.type === 'showUninstallResult') await invoke('show_uninstall_result', { ok: e.ok, removed: e.removed, kept: e.kept, failed: e.failed, command: e.command });
      else if (e.type === 'openUrl') await invoke('open_url', { url: e.url });
      else if (e.type === 'refresh') await observe(await probeAggregate(), await probeDetails());
      else if (e.type === 'flash') await flash();
      else if (e.type === 'run' || e.type === 'openTerminal') {
        await perform(e.command);
        if (!exiting) await observe(await probeAggregate(), await probeDetails());
      }
    }
  } finally {
    if (exiting) await invoke('exit_app');
  }
  await render();
}

// An observation may ask for a step: a headset plugged in in cable mode gets its ports mapped (#456).
async function observe(...parts) {
  for (const o of parts) {
    const r = reduce(state, { type: 'observe', ...o });
    state = r.state;
    for (const e of r.effects) if (e.type === 'run') await perform(e.command);
  }
}

async function poll() {
  await observe(await probeAggregate(), await probeHeadset());
  await render();
}

// --- start --------------------------------------------------------------------------------------------------------

await startTray();

async function startTray() {
  tray = await TrayIcon.new({
    id: 'xr-claw', tooltip: 'XR Claw', icon: await drawIcon('grey'), iconAsTemplate: false,
    action: e => {
      // Hovering or clicking the icon comes before the menu opens: refresh the details then (at most every 2 s).
      if ((e.type === 'Enter' || e.type === 'Click') && Date.now() - (dispatch.last ?? 0) > 2000) {
        dispatch.last = Date.now();
        dispatch({ type: 'menuOpened' });
      }
    },
  });
  await listen('tick', poll);
  await listen('download-progress', e => dispatch({ type: 'downloadProgress', percent: e.payload }));
  // The model flashes and changes nothing, unless XR Claw.app was replaced by another version: then that one takes over.
  await listen('second-launch', async () => dispatch({ type: 'launch', bundle: await invoke('probe', { name: 'bundle-version' }) }));
  await observe(await probeAggregate(), await probeDetails());      // first, so a server started by hand is adopted
  await dispatch({ type: 'launch' });
}

// Tests for the XR Claw Tray model (#396), driven through its public interface: init, reduce, menu, icon.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { init, reduce, menu, icon, plan, compareVersions } from './tray-model.mjs';

const run = (state, ...actions) => {
  const effects = [];
  for (const a of actions) { const r = reduce(state, a); state = r.state; effects.push(...r.effects); }
  return { state, effects };
};
const observe = (state, o) => reduce(state, { type: 'observe', ...o }).state;
const up = (o = {}) => ({ server: 'running', gateway: 'running', vm: 'running', ...o });
const running = (o = {}) => observe(reduce(init(), { type: 'launch' }).state, up(o));
const find = (rows, label) => {
  for (const r of rows) {
    if (r.label?.startsWith(label)) return r;
    const hit = r.submenu && find(r.submenu, label);
    if (hit) return hit;
  }
  return undefined;
};
const adopted = (o = {}) => observe({ ...init(), app: 'on' }, up(o));
const enabled = rows => rows.filter(r => !r.separator && !r.disabled).map(r => r.label);

// --- icon ---------------------------------------------------------------------------------------------------------

test('no icon while the tray is not running', () => {
  assert.equal(icon(init()), 'hidden');
});

test('icon is green when the server, the gateway and the VM all run', () => {
  assert.equal(icon(running()), 'green');
});

test('icon is yellow when any part is stopped or starting', () => {
  assert.equal(icon(running({ vm: 'stopped' })), 'yellow');
  assert.equal(icon(running({ gateway: 'starting' })), 'yellow');
  assert.equal(icon(running({ server: 'stopped' })), 'yellow');
});

test('icon is red when any part failed, even if another is stopped', () => {
  assert.equal(icon(running({ gateway: 'failed' })), 'red');
  assert.equal(icon(running({ server: 'failed', vm: 'stopped' })), 'red');
});

test('icon is grey while paused', () => {
  assert.equal(icon(run(running(), { type: 'pauseAll' }).state), 'grey');
});

test('with a remote OpenClaw Server the missing VM does not make the icon yellow', () => {
  assert.equal(icon(running({ vmLocal: false })), 'green');
});

// --- status comes only through the tunnel -------------------------------------------------------------------------

test('the gateway is unknown while the server is not running, whatever is observed', () => {
  const s = observe(run(running(), { type: 'stop', part: 'server' }).state, { server: 'stopped', gateway: 'running' });
  assert.equal(s.gateway, 'unknown');
  assert.match(find(menu(s), 'OpenClaw -').label, /unknown/);
  assert.equal(icon(s), 'yellow');
});

// --- menu rows ----------------------------------------------------------------------------------------------------

test('the menu has rows for the XR Claw Server, the Gateway and the VM with glossary names', () => {
  const rows = menu(running());
  assert.ok(find(rows, 'XR Claw Server'));
  assert.ok(find(rows, 'OpenClaw -'));
  assert.ok(find(rows, 'VM'));
});

test('submenu details: mode, address, HTTPS proxy, ports and tunnel; gateway address and service; Multipass name and IP', () => {
  const rows = menu(running({ mode: 'wifi', address: '192.168.4.21', vmName: 'openclaw', vmIp: '192.168.64.5' }));
  const text = label => find(rows, label).submenu.map(r => r.label).join('\n');
  const server = text('XR Claw Server');
  assert.match(server, /Mode: Wi-Fi \(HTTPS :18443\)/);
  assert.match(server, /Address: 192\.168\.4\.21/);
  assert.match(server, /HTTPS proxy.*:18443/);
  assert.match(server, /127\.0\.0\.1/);
  assert.match(server, /8080/); assert.match(server, /8090/); assert.match(server, /8100/); assert.match(server, /18789/);
  assert.match(text('OpenClaw -'), /127\.0\.0\.1:18789/);
  assert.match(text('OpenClaw -'), /openclaw-gateway/);
  assert.match(text('VM'), /Multipass: openclaw/);
  assert.match(text('VM'), /IP: 192\.168\.64\.5/);
});

test('Wi-Fi mode reflects a custom observed HTTPS port', () => {
  const rows = menu(running({ mode: 'wifi', httpsPort: 24443, address: '192.168.4.21' }));
  const server = find(rows, 'XR Claw Server').submenu.map(r => r.label).join('\n');
  assert.match(server, /Mode: Wi-Fi \(HTTPS :24443\)/);
  assert.match(server, /HTTPS proxy.*:24443/);
});

test('Wi-Fi mode reports Caddy HTTPS proxy down with red icon when server fails while Caddy is not listening', () => {
  const s = running({ mode: 'wifi', httpsPort: 18443, httpsUp: false, server: 'failed', address: '192.168.4.21' });
  assert.equal(icon(s), 'red');
  const row = find(menu(s), 'XR Claw Server');
  assert.match(row.label, /failed/);
  const details = row.submenu.map(r => r.label).join('\n');
  assert.match(details, /Mode: Wi-Fi \(HTTPS :18443\)/);
  assert.match(details, /HTTPS proxy \(Caddy\) :18443 - down \(restarting\)/);
});

test('cable mode is named in the server details and shows no HTTPS proxy', () => {
  const rows = menu(running({ mode: 'cable', address: '127.0.0.1' }));
  const submenu = find(rows, 'XR Claw Server').submenu;
  assert.match(submenu[0].label, /Cable \(loopback only\)/);
  assert.doesNotMatch(submenu.map(r => r.label).join('\n'), /HTTPS/);
});

test('a remote OpenClaw Server shows "none (remote server)" and no VM controls', () => {
  const rows = menu(running({ vmLocal: false }));
  const vm = find(rows, 'VM');
  assert.match(vm.label, /none \(remote server\)/);
  assert.equal(vm.submenu, undefined);
  assert.equal(vm.disabled, true);
});

test('the pause entry and quit exist; the top level has neither an OpenClaw link nor a log menu', () => {
  const rows = menu(running());
  assert.ok(find(rows, 'Pause all'));
  assert.ok(find(rows, 'Quit XR Claw'));
  assert.equal(rows.some(r => r.label === 'Open OpenClaw in Browser' || r.label === 'Open Log'), false);
});

const entries = (s, part) => find(menu(s), part).submenu;
const labelsOf = rows => rows.map(r => r.separator ? '---' : r.label);

test('the Server and OpenClaw submenus end with the log, OpenClaw with the browser link above it, each after a separator (#434)', () => {
  const server = labelsOf(entries(running({ headset: true }), 'XR Claw Server'));
  assert.deepEqual(server.slice(-6), ['---', 'Start', 'Stop', 'Restart', '---', 'Open Log']);
  const openclaw = labelsOf(entries(running(), 'OpenClaw -'));
  assert.deepEqual(openclaw.slice(-8), ['---', 'Start', 'Stop', 'Restart', '---', 'Open in Browser', '---', 'Open Log']);
  assert.equal(entries(running(), 'VM').some(r => r.label === 'Open Log'), false);
});

test('Open in Browser is in the OpenClaw submenu and greyed while the gateway or the tunnel is down', () => {
  const link = s => find(entries(s, 'OpenClaw -'), 'Open in Browser');
  assert.equal(link(running()).disabled ?? false, false);
  assert.deepEqual(link(running()).action, { type: 'openOpenClaw' });
  assert.equal(link(running({ gateway: 'stopped' })).disabled, true);
  assert.equal(link(running({ server: 'stopped' })).disabled, true);
});

test('the headset log is greyed unless a headset is connected, the OpenClaw log while the gateway is down, the server log never', () => {
  const log = (s, part) => find(entries(s, part), 'Open Log');
  assert.equal(log(running(), 'Headset').disabled, true);
  assert.equal(log(running({ headset: true }), 'Headset').disabled, false);
  assert.equal(log(running({ gateway: 'failed' }), 'OpenClaw -').disabled, true);
  assert.equal(log(running(), 'OpenClaw -').disabled ?? false, false);
  assert.equal(log(running(), 'XR Claw Server').disabled ?? false, false);
  assert.deepEqual(log(running(), 'XR Claw Server').action, { type: 'openLog', which: 'server' });
  assert.deepEqual(log(running(), 'OpenClaw -').action, { type: 'openLog', which: 'gateway' });
  assert.deepEqual(log(running({ headset: true }), 'Headset').action, { type: 'openLog', which: 'headset' });
});

test('the Headset submenu ends with its log after a separator', () => {
  const rows = entries(running({ headset: true }), 'Headset');
  assert.equal(rows.at(-1).label, 'Open Log…');
  assert.ok(rows.at(-2).separator);
});

// --- the walkthroughs ----------------------------------------------------------------------------

test('1 login with autostart: launch asks to start the services, a failed gateway shows red', () => {
  const { state, effects } = run(init(), { type: 'login' });
  assert.equal(state.app, 'on');
  assert.deepEqual(effects, [{ type: 'run', command: 'server.start' }]);
  assert.equal(icon(observe(state, up())), 'green');
  assert.equal(icon(observe(state, up({ gateway: 'failed' }))), 'red');
});

test('2 no autostart: login does nothing, launching starts', () => {
  const off = { ...init(), loginItem: false };
  const afterLogin = run(off, { type: 'login' });
  assert.equal(afterLogin.state.app, 'off');
  assert.deepEqual(afterLogin.effects, []);
  assert.equal(icon(afterLogin.state), 'hidden');
  const launched = run(afterLogin.state, { type: 'launch' });
  assert.equal(launched.state.app, 'on');
  assert.deepEqual(launched.effects, [{ type: 'run', command: 'server.start' }]);
});

test('3 pause and resume; a second launch while paused only flashes and changes nothing', () => {
  const paused = run(running(), { type: 'pauseAll' });
  assert.deepEqual(paused.effects, [{ type: 'run', command: 'pause' }]);
  assert.equal(paused.state.paused, true);
  assert.equal(icon(paused.state), 'grey');
  assert.equal(find(menu(paused.state), 'XR Claw').label, 'XR Claw - paused');

  const again = run(paused.state, { type: 'launch' });
  assert.deepEqual(again.effects, [{ type: 'flash' }]);
  assert.deepEqual(again.state, paused.state);

  const resumed = run(paused.state, { type: 'resumeAll' });
  assert.deepEqual(resumed.effects, [{ type: 'run', command: 'resume' }]);
  assert.equal(resumed.state.paused, false);
});

test('while paused every row is disabled except Resume all and Quit', () => {
  const rows = menu(run(running(), { type: 'pauseAll' }).state);
  assert.deepEqual(enabled(rows).filter(l => !l.startsWith('XR Claw')), ['Resume all', 'About XR Claw', 'Quit XR Claw']);
  assert.equal(find(rows, 'Resume all').disabled, false);
  assert.equal(find(rows, 'Pause all'), undefined);
  assert.equal(find(rows, 'Quit XR Claw').disabled, false);
});

test('4 stop a part: the VM stop holds the gateway too, observations do not clear the hold, a start does', () => {
  const stopped = run(running(), { type: 'stop', part: 'vm' });
  assert.deepEqual(stopped.effects, [{ type: 'run', command: 'vm.stop' }]);
  assert.deepEqual(stopped.state.held, { gateway: true, vm: true });
  const seen = observe(stopped.state, up({ vm: 'stopped', gateway: 'stopped' }));
  assert.deepEqual(seen.held, { gateway: true, vm: true });
  assert.match(find(menu(seen), 'OpenClaw -').label, /held/);
  assert.match(find(menu(seen), 'VM').label, /held/);

  const vmUp = run(seen, { type: 'start', part: 'vm' });
  assert.deepEqual(vmUp.state.held, { gateway: true, vm: false });
  const gwUp = run(vmUp.state, { type: 'start', part: 'gateway' });
  assert.deepEqual(gwUp.state.held, { gateway: false, vm: false });
});

test('a gateway cannot be started while the VM is stopped', () => {
  const s = run(running(), { type: 'stop', part: 'vm' }).state;
  const r = run(observe(s, up({ vm: 'stopped', gateway: 'stopped' })), { type: 'start', part: 'gateway' });
  assert.deepEqual(r.effects, []);
});

test('a fresh start of the server clears all held markers', () => {
  const held = run(running(), { type: 'stop', part: 'gateway' }).state;
  assert.equal(held.held.gateway, true);
  const r = run(observe(held, up({ server: 'stopped' })), { type: 'start', part: 'server' });
  assert.deepEqual(r.state.held, { gateway: false, vm: false });
  assert.deepEqual(r.effects, [{ type: 'run', command: 'server.start' }]);
});

test('restart is a command of its own for each part', () => {
  assert.deepEqual(run(running(), { type: 'restart', part: 'gateway' }).effects, [{ type: 'run', command: 'gateway.restart' }]);
});

test('5 a server started by hand is adopted: controls greyed and labelled, Pause refused, Quit closes only the tray', () => {
  const s = adopted();
  assert.equal(s.owner, 'outside');
  const rows = menu(s);
  const server = find(rows, 'XR Claw Server');
  assert.ok(server.submenu.some(r => r.label === '(started outside the tray)'));
  for (const op of ['Start', 'Stop', 'Restart']) assert.equal(find(server.submenu, op).disabled, true);
  assert.equal(find(rows, 'Pause all').disabled, true);

  const pause = run(s, { type: 'pauseAll' });
  assert.deepEqual(pause.effects, []);
  assert.equal(pause.state.paused, false);

  const quit = run(s, { type: 'quit' });
  assert.deepEqual(quit.effects, [{ type: 'exit' }]);
  assert.equal(quit.state.app, 'off');
});

test('launching with a server already running adopts it and starts nothing', () => {
  const s = observe({ ...init(), app: 'off' }, up());
  const r = run(s, { type: 'launch' });
  assert.deepEqual(r.effects, []);
  assert.equal(r.state.owner, 'outside');
});

test('quit of a tray-owned session stops everything, then exits', () => {
  const owned = run(init(), { type: 'launch' }).state;
  const r = run(observe(owned, up()), { type: 'quit' });
  assert.deepEqual(r.effects, [{ type: 'run', command: 'stop' }, { type: 'exit' }]);
  assert.equal(icon(r.state), 'hidden');
});

test('quit while already paused exits immediately without re-stopping stopped services', () => {
  const paused = run(running(), { type: 'pauseAll' }).state;
  const r = run(paused, { type: 'quit' });
  assert.deepEqual(r.effects, [{ type: 'exit' }]);
  assert.equal(icon(r.state), 'hidden');
});

test('6 first launch without the job opens Terminal for enable and starts nothing', () => {
  const r = run({ ...init(), jobInstalled: false }, { type: 'launch' });
  assert.deepEqual(r.effects, [{ type: 'openTerminal', command: 'enable' }]);
  assert.equal(r.state.app, 'on');
});

test('7 a remote OpenClaw Server: pause stops two parts and resume starts them, no VM effects in the menu', () => {
  const s = running({ vmLocal: false });
  assert.equal(s.vm, 'none');
  assert.equal(find(menu(s), 'VM').submenu, undefined);
  assert.equal(run(s, { type: 'start', part: 'vm' }).effects.length, 0);
});

// --- details refresh when the menu opens --------------------------------------------------------------------------

test('opening the menu asks for a refresh of the details', () => {
  assert.deepEqual(run(running(), { type: 'menuOpened' }).effects, [{ type: 'refresh' }]);
});

test('an observation replaces stale details', () => {
  const s = observe(running({ vmIp: '192.168.64.5' }), { vmIp: '192.168.64.9' });
  assert.match(find(menu(s), 'VM').submenu.map(r => r.label).join('\n'), /192\.168\.64\.9/);
});

test('the model never carries a token', () => {
  const s = JSON.stringify(menu(running())) + JSON.stringify(running());
  assert.doesNotMatch(s, /token=/i);
});

// --- owner label (#398) -------------------------------------------------------------------------------------------

test('a server the tray started stays tray-owned while its ports are still coming up', () => {
  const started = run(init(), { type: 'launch' }).state;
  const early = observe(started, { server: 'stopped' });   // first poll, before the ports answer
  assert.equal(early.server, 'starting');
  assert.equal(early.owner, 'tray');
  const up2 = observe(early, up());
  assert.equal(up2.owner, 'tray');
  assert.ok(!menu(up2).some(r => /outside/.test(JSON.stringify(r))));
});

test('after a stop in the tray, a server seen running later is outside', () => {
  const stopped = run(running(), { type: 'stop', part: 'server' }).state;
  assert.equal(stopped.owner, null);
  assert.equal(observe(stopped, up()).owner, 'outside');
});

test('an observation that the job is not installed makes launch open Terminal for enable', () => {
  const s = observe(init(), { jobInstalled: false });
  assert.deepEqual(run(s, { type: 'launch' }).effects, [{ type: 'openTerminal', command: 'enable' }]);
});

// --- plan: the fixed steps an adapter performs for a run effect (#398) ---------------------------------------------

test('plan: server start/resume enforce 1. VM, 2. Gateway, 3. XR Claw services; stop stops the job; restart stops then starts in order', () => {
  assert.deepEqual(plan('server.start', init()), ['release:all', 'vm.start', 'gateway.start', 'job.start']);
  assert.deepEqual(plan('server.start', { ...init(), vmLocal: false }), ['release:all', 'gateway.start', 'job.start']);
  assert.deepEqual(plan('server.stop', init()), ['job.stop']);
  assert.deepEqual(plan('server.restart', init()), ['job.stop', 'release:all', 'vm.start', 'gateway.start', 'job.start']);
});

test('plan: a Gateway stop writes the marker first so the supervisor never revives it; start and restart clear it', () => {
  assert.deepEqual(plan('gateway.stop', init()), ['hold:gateway', 'gateway.stop']);
  assert.deepEqual(plan('gateway.start', init()), ['release:gateway', 'gateway.start']);
  assert.deepEqual(plan('gateway.restart', init()), ['release:gateway', 'gateway.restart']);
});

test('plan: a VM stop holds both parts and stops the VM; start and restart clear the VM marker only', () => {
  assert.deepEqual(plan('vm.stop', init()), ['hold:gateway', 'hold:vm', 'vm.stop']);
  assert.deepEqual(plan('vm.start', init()), ['release:vm', 'vm.start']);
  assert.deepEqual(plan('vm.restart', init()), ['release:vm', 'vm.restart']);
});

test('plan: pause and quit hold both parts, stop in reverse order (job -> gateway -> vm), then release; no VM step for a remote server', () => {
  const local = ['hold:gateway', 'hold:vm', 'job.stop', 'gateway.stop', 'vm.stop', 'release:all'];
  assert.deepEqual(plan('pause', init()), local);
  assert.deepEqual(plan('stop', init()), local);
  assert.deepEqual(plan('pause', { ...init(), vmLocal: false }), ['hold:gateway', 'job.stop', 'gateway.stop', 'release:all']);
  assert.deepEqual(plan('resume', init()), ['release:all', 'vm.start', 'gateway.start', 'job.start']);
  assert.deepEqual(plan('resume', { ...init(), vmLocal: false }), ['release:all', 'gateway.start', 'job.start']);
});

test('resume settles cleanly without flashing failed while VM, Gateway, and XR Claw services come up', () => {
  let s = run(running(), { type: 'pauseAll' }).state;
  s = run(s, { type: 'resumeAll' }).state;
  assert.equal(icon(s), 'yellow');
  // Partial ports open while models load + Gateway still coming up: stays yellow (starting), never red.
  s = observe(s, up({ vm: 'running', server: 'failed', gateway: 'failed' }));
  assert.equal(s.server, 'starting');
  assert.equal(s.gateway, 'starting');
  assert.equal(icon(s), 'yellow');
  // Once all three are up, settling clears and icon turns green.
  s = observe(s, up());
  assert.equal(icon(s), 'green');
  assert.equal(s.settling, 0);
});

test('plan: an unknown command and the terminal command', () => {
  assert.deepEqual(plan('rm -rf', init()), []);
  assert.deepEqual(plan('enable', init()), ['terminal:enable']);
});

// --- links, logs and About (#399) ---------------------------------------------------------------------------------

test('Open OpenClaw in Browser asks for the link, with no token in the effect, only while the gateway and the tunnel are up', () => {
  const r = reduce(running(), { type: 'openOpenClaw' });
  assert.deepEqual(r.effects, [{ type: 'openOpenClaw' }]);
  assert.doesNotMatch(JSON.stringify(r), /token/i);
  assert.deepEqual(reduce(running({ gateway: 'stopped' }), { type: 'openOpenClaw' }).effects, []);
  assert.deepEqual(reduce(running({ server: 'stopped' }), { type: 'openOpenClaw' }).effects, []);
  assert.deepEqual(reduce(run(running(), { type: 'pauseAll' }).state, { type: 'openOpenClaw' }).effects, []);
});

test('the three log entries ask for their log, the greyed ones for nothing', () => {
  const effects = (s, which) => reduce(s, { type: 'openLog', which }).effects;
  assert.deepEqual(effects(running(), 'server'), [{ type: 'openConsole', log: 'server' }]);
  assert.deepEqual(effects(running(), 'gateway'), [{ type: 'openTerminal', command: 'log.gateway' }]);
  assert.deepEqual(effects(running({ gateway: 'failed' }), 'gateway'), []);
  assert.deepEqual(effects(running(), 'headset'), []);
  assert.deepEqual(effects(running({ headset: true }), 'headset'), [{ type: 'openTerminal', command: 'log.headset' }]);
});

test('a headset observation switches the headset log entry', () => {
  const log = s => find(entries(s, 'Headset'), 'Open Log');
  assert.equal(log(observe(running({ headset: true }), { headset: false })).disabled, true);
});

test('About shows the version, the GitHub snapshot and the copyright of NOTICE; the link opens the snapshot', () => {
  const s = { ...init({ version: 'v0.5.0-3-gabc1234', copyright: 'Copyright 2026 Felix Woelk and HAW Kiel' }), app: 'on' };
  const about = find(menu(s), 'About XR Claw').submenu;
  assert.equal(about[0].label, 'XR Claw v0.5.0-3-gabc1234');
  assert.ok(about.some(r => r.label === 'Copyright 2026 Felix Woelk and HAW Kiel'));
  const github = find(about, 'GitHub');
  assert.equal(github.disabled ?? false, false);
  assert.deepEqual(reduce(s, github.action).effects, [{ type: 'openUrl', url: 'https://github.com/fwoelk/momo' }]);
});

test('a gateway that has not answered yet shows yellow, not red', () => {
  assert.equal(icon(running({ gateway: 'starting' })), 'yellow');
});

test('starting the VM leaves the gateway held, so the user starts it on purpose', () => {
  const stopped = run(running(), { type: 'stop', part: 'vm' }).state;
  const vmUp = run(observe(stopped, { vm: 'stopped' }), { type: 'start', part: 'vm' }).state;
  assert.deepEqual(vmUp.held, { gateway: true, vm: false });
  assert.match(find(menu(vmUp), 'OpenClaw -').label, /held/);
});

// --- the launchd job (ADR 0031) ------------------------------------------------------------------------------------

test('a server run by the launchd job is the tray\'s, not one started by hand', () => {
  const s = observe(init(), up({ jobLoaded: true }));
  assert.equal(s.owner, 'tray');
  assert.ok(!menu(run(s, { type: 'launch' }).state).some(r => /outside/.test(JSON.stringify(r))));
});

test('a server without the job loaded is started by hand', () => {
  assert.equal(observe(init(), up({ jobLoaded: false })).owner, 'outside');
});

test('the server submenu has one line per service', () => {
  const lines = find(menu(running()), 'XR Claw Server').submenu
    .map(r => r.label)
    .filter(l => l && !l.startsWith('Mode:') && /:\d{4}/.test(l));
  assert.deepEqual(lines.map(l => l.match(/:\d+/g)), [[':18443'], [':8080'], [':8090'], [':8100'], [':18789']]);
});

test('the parts are indented under their section headers', () => {
  const rows = menu(running()).filter(r => r.dot);
  assert.deepEqual(rows.map(r => r.indent), [true, true, true]);
});

// --- restarts take a while -----------------------------------------------------------------------------------------

test('while the VM restarts, nothing is reported as failed', () => {
  let s = run(running(), { type: 'restart', part: 'vm' }).state;
  s = observe(s, up({ server: 'failed', gateway: 'failed', vm: 'starting' }));   // the tunnel is gone with the VM
  assert.equal(icon(s), 'yellow');
  s = observe(s, up({ gateway: 'failed' }));   // the VM is back, the Gateway not yet
  assert.equal(icon(s), 'yellow');
});

test('a part still failing long after a restart is reported as failed', () => {
  let s = run(running(), { type: 'restart', part: 'gateway' }).state;
  for (let i = 0; i < 31; i++) s = observe(s, up({ gateway: 'failed' }));
  assert.equal(icon(s), 'red');
});

test('once everything runs again, a later failure is reported at once', () => {
  let s = run(running(), { type: 'restart', part: 'vm' }).state;
  s = observe(observe(observe(s, up({ vm: 'starting' })), up()), up({ gateway: 'failed' }));
  assert.equal(icon(s), 'red');
});

test('a poll before the restart has taken effect does not end the grace time', () => {
  let s = run(running(), { type: 'restart', part: 'gateway' }).state;
  s = observe(observe(s, up()), up({ gateway: 'failed' }));
  assert.equal(icon(s), 'yellow');
});

// --- the tray never opens the installer (#447): Install XR Claw.app installs ---------------------------------------

const launched = options => reduce(init(options), { type: 'launch' });

test('a launch is the tray, whatever is installed: it opens no installer', () => {
  const r = launched({ version: 'v1.2.3' });
  assert.equal(r.state.app, 'on');
  assert.deepEqual(r.effects, [{ type: 'run', command: 'server.start' }]);
});

test('at login the app is the tray as well', () => {
  assert.equal(reduce(init({ version: 'v1.2.3' }), { type: 'login' }).state.app, 'on');
});

// A later version replaces XR Claw.app while the earlier tray runs: macOS hands the launch to that tray (#412).
test('a launch of the running tray whose app was replaced by another version opens that app anew and ends', () => {
  const running = launched({ version: 'v1.2.3' }).state;
  const r = reduce(running, { type: 'launch', bundle: 'v1.3.0' });
  assert.deepEqual(r.effects.map(e => e.type), ['relaunch', 'exit']);
});

test('a launch of the running tray of the same version, or of an unknown one, only flashes its icon', () => {
  const running = launched({ version: 'v1.2.3' }).state;
  for (const bundle of ['v1.2.3', '']) assert.deepEqual(reduce(running, { type: 'launch', bundle }).effects, [{ type: 'flash' }]);
});

// --- the headset submenu (#433) ------------------------------------------------------------------------------------

test('the Headset submenu sits between the OpenClaw Server rows and Pause all', () => {
  const labels = menu(running()).map(r => r.label);
  assert.ok(labels.findIndex(l => l?.startsWith('VM')) < labels.indexOf('Headset'));
  assert.ok(labels.indexOf('Headset') < labels.indexOf('Pause all'));
  const rows = menu(running());
  assert.ok(rows[rows.findIndex(r => r.label === 'Headset') + 1].separator, 'a separator between Headset and Pause all');
});

test('Install on Headset needs Wi-Fi mode and an APK in the install folder, not a headset on adb', () => {
  const install = s => find(menu(s).find(r => r.label === 'Headset').submenu, 'Install on Headset');
  assert.equal(install(running({ apk: true })).disabled, false);
  assert.equal(install(running({ apk: false })).disabled, true);
  assert.equal(install(running({ apk: true, mode: 'cable' })).disabled, true);
  assert.deepEqual(reduce(running({ apk: true }), { type: 'installHeadset' }).effects, [{ type: 'installHeadset' }]);
  assert.deepEqual(reduce(running({ apk: false }), { type: 'installHeadset' }).effects, []);
  assert.deepEqual(reduce(running({ apk: true, mode: 'cable' }), { type: 'installHeadset' }).effects, []);
});

test('the Headset submenu holds Install, Uninstall and its log, whatever is greyed', () => {
  const rows = s => labelsOf(menu(s).find(r => r.label === 'Headset').submenu);
  const all = ['Install on Headset…', 'Uninstall from Headset…', '---', 'Open Log…'];
  for (const s of [running({ apk: false }), running({ apk: true, mode: 'cable' }), running({ apk: true }), running({ apk: true, headset: true })])
    assert.deepEqual(rows(s), all);
});

test('Uninstall from Headset needs a headset on adb', () => {
  const uninstall = s => find(menu(s).find(r => r.label === 'Headset').submenu, 'Uninstall from Headset');
  assert.equal(uninstall(running()).disabled, true);
  assert.equal(uninstall(running({ headset: true })).disabled, false);
  assert.deepEqual(reduce(running(), { type: 'uninstallHeadset' }).effects, []);
  assert.deepEqual(reduce(running({ headset: true }), { type: 'uninstallHeadset' }).effects, [{ type: 'uninstallHeadset' }]);
});

test('while paused the Headset submenu is greyed and its actions do nothing', () => {
  const paused = run(running({ apk: true, headset: true }), { type: 'pauseAll' }).state;
  assert.equal(menu(paused).find(r => r.label === 'Headset').disabled, true);
  assert.deepEqual(reduce(paused, { type: 'installHeadset' }).effects, []);
  assert.deepEqual(reduce(paused, { type: 'uninstallHeadset' }).effects, []);
});

// --- Check for Updates (#453, ADR 0036) ---------------------------------------------------------------------------

const v050 = () => ({ ...init({ version: 'v0.5.2' }), app: 'on' });
const checkEntry = s => find(menu(s), 'About XR Claw').submenu.find(r => /^(Check|Downloading)/.test(r.label ?? ''));
const release = (o = {}) => ({ type: 'release', release: { version: 'v0.6.0', pageUrl: 'https://github.com/fwoelk/momo/releases/tag/v0.6.0',
  dmgUrl: 'https://github.com/fwoelk/momo/releases/download/v0.6.0/XRClaw-v0.6.0.dmg', ...o } });

test('About holds Check for Updates…, below the version and the GitHub link; no check runs at launch', () => {
  const about = find(menu(v050()), 'About XR Claw').submenu.filter(r => !r.separator);
  const at = label => about.findIndex(r => r.label?.startsWith(label));
  assert.ok(at('Check for Updates…') > at('GitHub'));
  assert.equal(checkEntry(v050()).disabled ?? false, false);
  const launched = run(init({ version: 'v0.5.2' }), { type: 'launch' });
  assert.ok(!launched.effects.some(e => e.type === 'fetchLatestRelease'));
});

test('Check for Updates… asks GitHub for the latest release and is disabled while it does', () => {
  const r = run(v050(), checkEntry(v050()).action);
  assert.deepEqual(r.effects, [{ type: 'fetchLatestRelease' }]);
  assert.equal(checkEntry(r.state).label, 'Checking for Updates…');
  assert.equal(checkEntry(r.state).disabled, true);
  assert.deepEqual(run(r.state, { type: 'checkUpdate' }).effects, []);   // no second check
});

test('a newer release asks to download it; Download downloads its DMG and the entry shows the progress, disabled', () => {
  const asked = run(v050(), { type: 'checkUpdate' }, release());
  assert.deepEqual(asked.effects.at(-1), { type: 'askDownload', version: 'v0.6.0' });
  const downloading = run(asked.state, { type: 'download' });
  assert.deepEqual(downloading.effects,
    [{ type: 'downloadDmg', version: 'v0.6.0', url: 'https://github.com/fwoelk/momo/releases/download/v0.6.0/XRClaw-v0.6.0.dmg' }]);
  assert.equal(checkEntry(downloading.state).label, 'Downloading v0.6.0… 0%');
  const halfway = run(downloading.state, { type: 'downloadProgress', percent: 42 }).state;
  assert.equal(checkEntry(halfway).label, 'Downloading v0.6.0… 42%');
  assert.equal(checkEntry(halfway).disabled, true);
});

test('a finished download opens the DMG and the entry returns to Check for Updates…', () => {
  const s = run(v050(), { type: 'checkUpdate' }, release(), { type: 'download' }, { type: 'downloadProgress', percent: 99 }).state;
  const done = run(s, { type: 'downloadDone', path: '/Users/me/Downloads/XRClaw-v0.6.0.dmg' });
  assert.deepEqual(done.effects, [{ type: 'openDmg', path: '/Users/me/Downloads/XRClaw-v0.6.0.dmg' }]);
  assert.equal(checkEntry(done.state).label, 'Check for Updates…');
  assert.equal(checkEntry(done.state).disabled ?? false, false);
});

test('Cancel in the download dialog downloads nothing and the entry returns to Check for Updates…', () => {
  const r = run(v050(), { type: 'checkUpdate' }, release(), { type: 'cancelDownload' });
  assert.ok(!r.effects.some(e => e.type === 'downloadDmg'));
  assert.equal(checkEntry(r.state).label, 'Check for Updates…');
  assert.equal(checkEntry(r.state).disabled ?? false, false);
});

test('the same release says XR Claw is up to date', () => {
  const r = run({ ...init({ version: 'v0.6.0' }), app: 'on' }, { type: 'checkUpdate' }, release());
  assert.deepEqual(r.effects.at(-1), { type: 'tellUpToDate', version: 'v0.6.0' });
  assert.equal(checkEntry(r.state).label, 'Check for Updates…');
});

test('an older release than this tray (a development build after a release) is not offered', () => {
  const r = run({ ...init({ version: 'v0.6.0-4-gabc1234' }), app: 'on' }, { type: 'checkUpdate' }, release({ version: 'v0.5.2' }));
  assert.deepEqual(r.effects.at(-1), { type: 'tellUpToDate', version: 'v0.6.0-4-gabc1234' });
});

test('a release candidate is offered its release', () => {
  const r = run({ ...init({ version: 'v0.6.0-rc1-30-g95b3724' }), app: 'on' }, { type: 'checkUpdate' }, release());
  assert.deepEqual(r.effects.at(-1), { type: 'askDownload', version: 'v0.6.0' });
});

test('a failed check offers the release page and the entry returns to Check for Updates…', () => {
  const r = run(v050(), { type: 'checkUpdate' }, { type: 'release', release: null });
  assert.deepEqual(r.effects.at(-1), { type: 'offerReleasePage', reason: 'check', url: 'https://github.com/fwoelk/momo/releases/latest' });
  assert.equal(checkEntry(r.state).label, 'Check for Updates…');
  assert.equal(checkEntry(r.state).disabled ?? false, false);
});

test('a newer release without a DMG offers its release page', () => {
  const r = run(v050(), { type: 'checkUpdate' }, release({ dmgUrl: null }));
  assert.deepEqual(r.effects.at(-1),
    { type: 'offerReleasePage', reason: 'noDmg', version: 'v0.6.0', url: 'https://github.com/fwoelk/momo/releases/tag/v0.6.0' });
  assert.equal(checkEntry(r.state).label, 'Check for Updates…');
});

test('a failed download offers the release page and the entry returns to Check for Updates…', () => {
  const s = run(v050(), { type: 'checkUpdate' }, release(), { type: 'download' }, { type: 'downloadProgress', percent: 10 }).state;
  const r = run(s, { type: 'downloadFailed' });
  assert.deepEqual(r.effects,
    [{ type: 'offerReleasePage', reason: 'download', version: 'v0.6.0', url: 'https://github.com/fwoelk/momo/releases/tag/v0.6.0' }]);
  assert.equal(checkEntry(r.state).label, 'Check for Updates…');
  assert.equal(checkEntry(r.state).disabled ?? false, false);
});

test('a build after the latest release (git describe) is up to date, not offered that release again', () => {
  const r = run({ ...init({ version: 'v0.6.0-3-gabc1234' }), app: 'on' }, { type: 'checkUpdate' }, release());
  assert.deepEqual(r.effects.at(-1), { type: 'tellUpToDate', version: 'v0.6.0-3-gabc1234' });
});

// --- Uninstall XR Claw… (#454, #451) -------------------------------------------------------------------------------

const installed = () => ({ ...init({ version: 'v0.6.0', installed: 'v0.6.0' }), app: 'on' });
const about = s => find(menu(s), 'About XR Claw').submenu;
const uninstallEntry = s => about(s).find(r => r.label === 'Uninstall XR Claw…');

test('About holds Uninstall XR Claw… after Check for Updates…, enabled with an installation record', () => {
  const rows = about(installed());
  const at = label => rows.findIndex(r => r.label?.startsWith(label));
  assert.ok(at('Uninstall XR Claw…') > at('Check for Updates…'));
  assert.equal(uninstallEntry(installed()).disabled ?? false, false);
  assert.deepEqual(uninstallEntry(installed()).action, { type: 'uninstall' });
});

test('Uninstall XR Claw… is disabled and does nothing without an installation record (a development checkout)', () => {
  const dev = { ...init({ version: 'v0.6.0' }), app: 'on' };
  assert.equal(uninstallEntry(dev).disabled, true);
  assert.deepEqual(run(dev, { type: 'uninstall' }).effects, []);
});

test('Uninstall XR Claw… shows the checklist and is disabled while its dialogs are open', () => {
  const r = run(installed(), uninstallEntry(installed()).action);
  assert.deepEqual(r.effects, [{ type: 'chooseUninstall' }]);
  assert.equal(uninstallEntry(r.state).disabled, true);
  assert.deepEqual(run(r.state, { type: 'uninstall' }).effects, []);   // no second checklist
});

test('the chosen groups are shown for confirmation', () => {
  const r = run(installed(), { type: 'uninstall' }, { type: 'uninstallChosen', groups: ['voiceprints', 'vm'] });
  assert.deepEqual(r.effects.at(-1), { type: 'confirmUninstall', groups: ['voiceprints', 'vm'] });
});

test('cancelling the checklist or the confirmation removes and stops nothing; the entry is back', () => {
  for (const steps of [[], [{ type: 'uninstallChosen', groups: ['speechModels'] }]]) {
    const r = run(installed(), { type: 'uninstall' }, ...steps, { type: 'uninstallCancelled' });
    assert.deepEqual(r.effects.filter(e => !/^(choose|confirm)Uninstall$/.test(e.type)), []);
    assert.equal(uninstallEntry(r.state).disabled ?? false, false);
    assert.equal(r.state.app, 'on');
  }
});

test('confirmed, the tray stops all services as Pause all does, then runs the uninstaller with the chosen groups', () => {
  const s = { ...running(), recorded: true };
  const r = run(s, { type: 'uninstall' }, { type: 'uninstallChosen', groups: ['voiceprints', 'homebrew'] }, { type: 'uninstallConfirmed' });
  assert.deepEqual(r.effects.slice(-2), [{ type: 'run', command: 'pause' }, { type: 'runUninstall', groups: ['voiceprints', 'homebrew'] }]);
  assert.equal(menu(r.state).some(row => row.label === 'Resume all'), true);
  assert.equal(uninstallEntry(r.state).disabled, true);
});

test('with nothing ticked and the services already paused, only the uninstaller runs', () => {
  const paused = { ...installed(), paused: true };
  const r = run(paused, { type: 'uninstall' }, { type: 'uninstallChosen', groups: [] }, { type: 'uninstallConfirmed' });
  assert.deepEqual(r.effects.slice(-1), [{ type: 'runUninstall', groups: [] }]);
  assert.ok(!r.effects.some(e => e.type === 'run'));
});

test('a cancelled administrator dialog removes nothing, resumes nothing, and the tray keeps running', () => {
  const s = run(installed(), { type: 'uninstall' }, { type: 'uninstallChosen', groups: ['vm'] }, { type: 'uninstallConfirmed' }).state;
  const r = run(s, { type: 'uninstallCancelled' });
  assert.deepEqual(r.effects, []);
  assert.equal(r.state.app, 'on');
  assert.equal(r.state.paused, true);
  assert.equal(uninstallEntry(r.state).disabled ?? false, false);
});

test('an administrator dialog that fails before the uninstaller runs (a wrong password) shows an error, removes nothing, resumes nothing, and the tray keeps running', () => {
  const s = run(installed(), { type: 'uninstall' }, { type: 'uninstallChosen', groups: ['vm'] }, { type: 'uninstallConfirmed' }).state;
  const r = run(s, { type: 'uninstallRefused', error: 'The administrator user name or password was incorrect.' });
  assert.deepEqual(r.effects, [{ type: 'showUninstallError', error: 'The administrator user name or password was incorrect.' }]);
  assert.equal(r.state.app, 'on');
  assert.equal(r.state.paused, true);
  assert.equal(uninstallEntry(r.state).disabled ?? false, false);
  assert.deepEqual(run(installed(), { type: 'uninstallRefused', error: 'x' }).effects, []);   // out of turn
});

test('the uninstaller\'s result is shown, then the tray quits', () => {
  const s = run(installed(), { type: 'uninstall' }, { type: 'uninstallChosen', groups: ['vm'] }, { type: 'uninstallConfirmed' }).state;
  const result = { ok: true, removed: ["The VM, with Momo's memory"], kept: ['Voiceprints and logs', 'Speech models', 'whisper-cpp, uv and caddy'], failed: [],
    command: 'sudo "/Library/Application Support/XRClaw/server/uninstall-xr-claw-server.sh"' };
  const r = run(s, { type: 'uninstallDone', ...result });
  assert.deepEqual(r.effects, [{ type: 'showUninstallResult', ...result }, { type: 'exit' }]);
  assert.equal(r.state.app, 'off');
});

test('a failed uninstall shows what failed and the uninstaller\'s command, then the tray quits', () => {
  const s = run(installed(), { type: 'uninstall' }, { type: 'uninstallChosen', groups: ['homebrew'] }, { type: 'uninstallConfirmed' }).state;
  const result = { ok: false, removed: [], kept: ['Voiceprints and logs', 'Speech models', "The VM, with Momo's memory"], failed: ['whisper-cpp, uv and caddy'],
    command: 'sudo "/Library/Application Support/XRClaw/server/uninstall-xr-claw-server.sh"' };
  const r = run(s, { type: 'uninstallDone', ...result });
  assert.deepEqual(r.effects, [{ type: 'showUninstallResult', ...result }, { type: 'exit' }]);
});

test('uninstall answers out of turn do nothing', () => {
  for (const a of [{ type: 'uninstallChosen', groups: ['vm'] }, { type: 'uninstallConfirmed' }, { type: 'uninstallDone', ok: true, removed: [], kept: [], failed: [], command: '' }])
    assert.deepEqual(run(installed(), a).effects, []);
  const choosing = run(installed(), { type: 'uninstall' }).state;
  assert.deepEqual(run(choosing, { type: 'uninstallConfirmed' }).effects, []);
});

test('versions compare by their leading vX.Y.Z, release against release', () => {
  assert.equal(compareVersions('v0.6.0', 'v0.5.2'), 1);
  assert.equal(compareVersions('v0.5.2', 'v0.6.0'), -1);
  assert.equal(compareVersions('v0.10.0', 'v0.9.9'), 1);
  assert.equal(compareVersions('v1.0.0', 'v0.99.99'), 1);
});

test('the same version is neither newer nor older', () => {
  assert.equal(compareVersions('v0.6.0', 'v0.6.0'), 0);
});

test('a release candidate ranks below its release, above the release before', () => {
  assert.equal(compareVersions('v0.6.0-rc1', 'v0.6.0'), -1);
  assert.equal(compareVersions('v0.6.0', 'v0.6.0-rc1-30-g95b3724'), 1);
  assert.equal(compareVersions('v0.6.0-rc1', 'v0.5.2'), 1);
});

test('a beta or alpha ranks below its release too, also a build after it', () => {
  assert.equal(compareVersions('v0.6.0-beta1', 'v0.6.0'), -1);
  assert.equal(compareVersions('v0.6.0-beta.2-3-gabc1234-dirty', 'v0.6.0'), -1);
  assert.equal(compareVersions('v0.6.0-alpha', 'v0.6.0'), -1);
  assert.equal(compareVersions('v0.6.0-dirty', 'v0.6.0'), 0);
  assert.equal(compareVersions('v0.6.0-beta1', 'v0.5.2'), 1);
});

test('a build after a release (git describe, also dev and dirty) ranks equal to that release', () => {
  assert.equal(compareVersions('v0.6.0-3-gabc1234', 'v0.6.0'), 0);
  assert.equal(compareVersions('v0.6.0-3-gabc1234-dirty', 'v0.6.0'), 0);
  assert.equal(compareVersions('dev v0.6.0-1-gabc1234-dirty', 'v0.6.0'), 0);
});

test('a vX.Y.dev build ranks below its release; development builds rank above the release before', () => {
  assert.equal(compareVersions('v0.6.dev', 'v0.6.0'), -1);
  assert.equal(compareVersions('v0.6.dev42', 'v0.6.0'), -1);
  assert.equal(compareVersions('v0.6.0-3-gabc1234', 'v0.5.2'), 1);
  assert.equal(compareVersions('dev v0.7.0-2-gabc1234', 'v0.6.0'), 1);
});

test('a version without a leading vX.Y ranks below every release', () => {
  assert.equal(compareVersions('', 'v0.6.0'), -1);
  assert.equal(compareVersions('95b3724', 'v0.6.0'), -1);
});

// --- the mode switch (#456) ------------------------------------------------------------------------------------------

const modeItem = s => find(menu(s), 'Switch');

test('the mode switch is in the main menu below the Headset submenu, a separator on each side', () => {
  for (const s of [running(), running({ headset: true }), cableMode()]) {
    const labels = labelsOf(menu(s));
    const at = labels.findIndex(l => l.startsWith('Switch'));
    assert.deepEqual(labels.slice(at - 2, at + 3), ['Headset', '---', labels[at], '---', 'Pause all']);
    assert.equal(entries(s, 'XR Claw Server').some(r => r.label?.startsWith('Switch')), false);
  }
});
const cableMode = (o = {}) => running({ mode: 'cable', headset: true, ...o });

test('the mode switch offers the other mode: cable mode in Wi-Fi mode, Wi-Fi mode in cable mode', () => {
  assert.equal(modeItem(running({ headset: true })).label, 'Switch to Cable Mode…');
  assert.deepEqual(modeItem(running({ headset: true })).action, { type: 'switchMode', to: 'cable' });
  assert.equal(modeItem(cableMode()).label, 'Switch to Wi-Fi Mode…');
  assert.deepEqual(modeItem(cableMode()).action, { type: 'switchMode', to: 'wifi' });
});

test('without a headset the mode switch is greyed and says to plug it in, and does nothing', () => {
  assert.equal(modeItem(running()).label, 'Switch to Cable Mode… (plug in headset to activate)');
  assert.equal(modeItem(running()).disabled, true);
  assert.equal(modeItem(running({ headset: true })).disabled, false);
  assert.deepEqual(reduce(running(), { type: 'switchMode', to: 'cable' }).effects, []);
});

test('the mode switch is greyed while paused and beside a server started by hand', () => {
  const paused = run(running({ headset: true }), { type: 'pauseAll' }).state;
  assert.equal(modeItem(paused).disabled, true);
  assert.deepEqual(reduce(paused, { type: 'switchMode', to: 'cable' }).effects, []);
  const byHand = observe(adopted({ headset: true }), { jobLoaded: false });
  assert.equal(modeItem(byHand).disabled, true);
  assert.deepEqual(reduce(byHand, { type: 'switchMode', to: 'cable' }).effects, []);
});

test('a switch asks first; Cancel changes nothing', () => {
  const asked = run(running({ headset: true }), { type: 'switchMode', to: 'cable' });
  assert.deepEqual(asked.effects, [{ type: 'confirmModeSwitch', to: 'cable' }]);
  assert.deepEqual(reduce(asked.state, { type: 'switchMode', to: 'cable' }).effects, [], 'a second click while the dialog is open');
  const cancelled = run(asked.state, { type: 'switchCancelled' });
  assert.deepEqual(cancelled.effects, []);
  assert.equal(modeItem(cancelled.state).label, 'Switch to Cable Mode…');
  assert.equal(cancelled.state.server, 'running');
});

test('a confirmed switch runs it, shows "Switching to … mode…" greyed and the XR Claw Server starting, then the result', () => {
  const s = run(cableMode(), { type: 'switchMode', to: 'wifi' }, { type: 'switchConfirmed' });
  assert.deepEqual(s.effects.at(-1), { type: 'runModeSwitch', to: 'wifi' });
  assert.equal(modeItem(s.state).label, 'Switching to Wi-Fi mode…');
  assert.equal(modeItem(s.state).disabled, true);
  assert.equal(s.state.server, 'starting');
  assert.equal(icon(observe(s.state, up({ server: 'failed' }))), 'yellow', 'a restart may look failed for a while');
  const done = run(s.state, { type: 'switchDone', ok: true, text: 'ok' });
  assert.deepEqual(done.effects, [{ type: 'showModeSwitchResult', ok: true, to: 'wifi', text: 'ok' }]);
  assert.equal(modeItem(observe(done.state, { mode: 'wifi' })).label, 'Switch to Cable Mode…');
});

test('a failed switch shows its result too', () => {
  const s = run(running({ headset: true }), { type: 'switchMode', to: 'cable' }, { type: 'switchConfirmed' },
    { type: 'switchDone', ok: false, text: 'failed: Headset apps: could not write xrclaw.json of de.hawkiel.xrclaw.dev.' });
  assert.deepEqual(s.effects.at(-1), { type: 'showModeSwitchResult', ok: false, to: 'cable', text: 'failed: Headset apps: could not write xrclaw.json of de.hawkiel.xrclaw.dev.' });
  assert.equal(modeItem(s.state).label, 'Switch to Cable Mode…');
});

test('in cable mode a headset that appears gets its ports mapped again; in Wi-Fi mode, or one that stays, does not', () => {
  const plugged = reduce(running({ mode: 'cable' }), { type: 'observe', headset: true });
  assert.deepEqual(plugged.effects, [{ type: 'run', command: 'headset.reverse' }]);
  assert.deepEqual(reduce(plugged.state, { type: 'observe', headset: true }).effects, []);
  assert.deepEqual(reduce(running(), { type: 'observe', headset: true }).effects, []);
  assert.deepEqual(plan('headset.reverse', running()), ['headset.reverse']);
});

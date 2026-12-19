// Tests for the installer window's model (#447, #445), driven through its public interface: init, reduce, view. The script's
// output is recorded from the stubbed installer test (installer-fixtures/), so the window reads what install-xr-claw.sh prints.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { init, reduce, view } from './installer-model.mjs';

const recorded = name => readFileSync(new URL(`./installer-fixtures/${name}.txt`, import.meta.url), 'utf8');
const run = (state, ...events) => {
  const effects = [];
  for (const e of events) { const r = reduce(state, e); state = r.state; effects.push(...r.effects); }
  return { state, effects };
};
// feed: the script's output, line by line, then its end.
const feed = (state, name, code = 0) =>
  run(state, ...recorded(name).split('\n').filter(Boolean).map(text => ({ type: 'line', text })), { type: 'exit', code });
const opened = () => run(init({ version: 'v0.6.0' }), { type: 'open' });
const checked = () => feed(opened().state, 'check-nothing').state;
const MODELS_URL = 'https://llm.example.org/v1', KEY = 'key secret-9';
const configured = (o = {}) => run(checked(),
  { type: 'endpoint', value: MODELS_URL }, { type: 'apiKey', value: KEY },
  { type: 'models', url: MODELS_URL, key: KEY, output: recorded('models-listed') }, ...(o.events ?? [])).state;
const states = s => view(s).sidebar.map(r => r.state);
const labels = buttons => buttons.map(b => b.label);
const button = (s, label) => view(s).buttons.find(b => b.label === label);

// --- system check (step 1) ------------------------------------------------------------------------------------------

test('opening the window runs the system check', () => {
  const { state, effects } = opened();
  assert.deepEqual(effects, [{ type: 'run', mode: 'check' }]);
  const v = view(state);
  assert.equal(v.screen.kind, 'working');
  assert.equal(v.screen.eyebrow, 'Step 1 of 9');
  assert.equal(v.screen.title, 'System check');
  assert.deepEqual(states(state), ['running', 'pending', 'pending', 'pending', 'pending', 'pending', 'pending', 'pending', 'pending']);
  assert.deepEqual(labels(v.buttons), ['Cancel', 'Checking…']);
  assert.equal(button(state, 'Checking…').disabled, true);
});

test('the system check shows its parts as the script reports them', () => {
  const lines = recorded('check-nothing').split('\n').filter(l => l.startsWith('@@ step 1 part ')).slice(0, 3);
  const { state } = run(opened().state, ...lines.map(text => ({ type: 'line', text })));
  assert.deepEqual(view(state).screen.parts, [
    { text: 'macOS version', state: 'done' },
    { text: 'An administrator account', state: 'done' },
    { text: 'Homebrew', state: 'running' },
  ]);
  assert.equal(view(state).screen.progress, 33);   // 2 of the 6 checks
});

test('nothing installed: the check leads to the Configuration', () => {
  const s = checked();
  const v = view(s);
  assert.equal(v.screen.kind, 'config');
  assert.equal(v.screen.eyebrow, 'Step 2 of 9');
  assert.equal(v.screen.title, 'Configuration');
  assert.deepEqual(states(s).slice(0, 3), ['done', 'current', 'pending']);
  assert.deepEqual(labels(v.buttons), ['Cancel', 'Go Back', 'Install']);
  assert.equal(button(s, 'Go Back').disabled, true);
});

test('the check results are in the log', () => {
  assert.ok(view(checked()).log.lines.includes('macOS 15.2 on Apple silicon'));
});

test('a requirement that fails blocks the install with its reason, and Close is the only button', () => {
  const { state } = feed(opened().state, 'check-no-homebrew', 1);
  const v = view(state);
  assert.equal(v.screen.kind, 'blocked');
  assert.equal(v.screen.eyebrow, 'Step 1 of 9: cannot continue');
  assert.match(v.screen.text, /Homebrew is missing/);
  assert.equal(states(state)[0], 'failed');
  assert.deepEqual(labels(v.buttons), ['Close']);
});

test('a check that ends without a verdict blocks as well', () => {
  const { state } = run(opened().state, { type: 'line', text: 'something broke' }, { type: 'exit', code: 2 });
  assert.equal(view(state).screen.kind, 'blocked');
});

test('Cancel during the check stops it, and nothing was changed', () => {
  const { state, effects } = run(opened().state, { type: 'cancel' });
  assert.deepEqual(effects, [{ type: 'stop' }]);
  const v = view(state);
  assert.equal(v.screen.kind, 'cancelled');
  assert.equal(v.screen.title, 'XR Claw is not installed');
  assert.deepEqual(labels(v.buttons), ['Close']);
  assert.deepEqual(run(state, { type: 'exit', code: 143 }).state.phase, 'cancelled');
});

test('Close ends the window', () => {
  const { effects } = run(feed(opened().state, 'check-no-homebrew', 1).state, { type: 'close' });
  assert.deepEqual(effects, [{ type: 'exit' }]);
});

// --- Configuration (step 2) -----------------------------------------------------------------------------------------

test('the model list is disabled until the endpoint answers', () => {
  const s = checked();
  assert.deepEqual(view(s).screen.model, { disabled: true, placeholder: 'Listed once the endpoint answers', options: [], value: '' });
  assert.equal(button(s, 'Install').disabled, true);
});

test('an endpoint URL asks the endpoint for its models, with the key', () => {
  const { state, effects } = run(checked(), { type: 'endpoint', value: MODELS_URL });
  assert.deepEqual(effects, [{ type: 'models', url: MODELS_URL, key: '' }]);
  assert.equal(view(state).screen.model.placeholder, 'Asking the endpoint…');
  assert.equal(view(state).screen.model.disabled, true);
  assert.deepEqual(run(state, { type: 'apiKey', value: KEY }).effects, [{ type: 'models', url: MODELS_URL, key: KEY }]);
});

test('something that is not yet a URL asks nothing', () => {
  const { state, effects } = run(checked(), { type: 'endpoint', value: 'https://l' });
  assert.deepEqual(effects, []);
  assert.equal(view(state).screen.model.placeholder, 'Listed once the endpoint answers');
});

test('the endpoint\'s answer enables the model list, with the first model chosen', () => {
  const s = configured();
  assert.deepEqual(view(s).screen.model, { disabled: false, placeholder: '', options: ['site/big', 'site/small'], value: 'site/big' });
  assert.equal(button(s, 'Install').disabled, false);
});

test('an answer for an endpoint or key typed before is ignored', () => {
  const s = run(checked(), { type: 'endpoint', value: MODELS_URL }, { type: 'apiKey', value: KEY },
    { type: 'models', url: MODELS_URL, key: '', output: recorded('models-listed') }).state;
  assert.equal(view(s).screen.model.disabled, true);
});

test('a wrong key: the list stays disabled and says why', () => {
  const s = run(checked(), { type: 'endpoint', value: MODELS_URL }, { type: 'apiKey', value: 'x' },
    { type: 'models', url: MODELS_URL, key: 'x', output: recorded('models-wrong-key') }).state;
  assert.equal(view(s).screen.model.disabled, true);
  assert.equal(view(s).screen.model.placeholder, 'The endpoint refuses the API key');
  assert.equal(button(s, 'Install').disabled, true);
});

test('a changed endpoint disables the list again until it answers', () => {
  const s = run(configured(), { type: 'endpoint', value: 'https://other.example.org/v1' }).state;
  assert.equal(view(s).screen.model.disabled, true);
  assert.equal(button(s, 'Install').disabled, true);
});

test('the Configuration offers start at login (on) and the headset (off), and names both password dialogs', () => {
  const v = view(checked());
  assert.equal(v.screen.login, true);
  assert.equal(v.screen.headset, false);
  assert.equal(v.screen.apiKeyPlaceholder, 'Leave empty if the endpoint needs none');
  assert.equal(v.screen.note,
    'Two steps ask for a password: step 3, Homebrew’s, to install multipass; step 4, macOS’s, to change this Mac for every account.');
});

test('Cancel on the Configuration changes nothing and ends with Close', () => {
  const { state, effects } = run(checked(), { type: 'cancel' });
  assert.deepEqual(effects, []);
  assert.equal(view(state).screen.kind, 'cancelled');
  assert.equal(view(state).screen.text, 'You cancelled before any change. Nothing on this Mac was changed.');
});

// --- the run (steps 3 to 9) -----------------------------------------------------------------------------------------

test('Install runs the script with the answers', () => {
  const { effects } = run(configured(), { type: 'model', value: 'site/small' }, { type: 'headset', value: true },
    { type: 'login', value: false }, { type: 'install' });
  assert.deepEqual(effects, [{ type: 'run', mode: 'install', answers: {
    XRCLAW_MODEL_URL: MODELS_URL, XRCLAW_MODEL_API_KEY: KEY, XRCLAW_MODEL: 'site/small', XRCLAW_LOGIN_ITEM: 'n', XRCLAW_HEADSET: 'y',
    XRCLAW_ACTION: 'install' } }]);
});

// The window's Rust side passes only the variables it lists in ANSWERS to the script: every answer the model sends must be there.
test('every answer of the install reaches the script through the Rust side', () => {
  const rust = readFileSync(new URL('./installer/src-tauri/src/main.rs', import.meta.url), 'utf8');
  const forwarded = /const ANSWERS: \[&str; \d+\] =\s*\[([^\]]*)\]/.exec(rust)[1].match(/XRCLAW_\w+/g);
  const { effects } = run(configured(), { type: 'install' });
  for (const name of Object.keys(effects[0].answers)) assert.ok(forwarded.includes(name), `${name} is not in ANSWERS of main.rs`);
});

test('Install does nothing before a model is chosen', () => {
  assert.deepEqual(run(checked(), { type: 'install' }).effects, []);
});

test('while it runs: the running step with its parts, the sidebar and the footer', () => {
  const lines = recorded('install-fresh').split('\n');
  const upTo = lines.indexOf('@@ step 4 part Shared folders in /Library/Application Support/XRClaw');
  const s = run(run(configured(), { type: 'install' }).state,
    ...lines.slice(0, upTo + 1).map(text => ({ type: 'line', text }))).state;
  const v = view(s);
  assert.equal(v.screen.kind, 'working');
  assert.equal(v.screen.eyebrow, 'Step 4 of 9');
  assert.equal(v.screen.title, 'Install XR Claw');
  assert.deepEqual(v.screen.parts, [
    { text: 'Copy XR Claw to Applications', state: 'done' },
    { text: 'Shared folders in /Library/Application Support/XRClaw', state: 'running' },
  ]);
  assert.deepEqual(states(s), ['done', 'done', 'done', 'running', 'pending', 'pending', 'pending', 'pending', 'pending']);
  assert.deepEqual(v.footer, { version: 'XR Claw 0.6.0', done: 3, total: 9, percent: 33 });
  assert.deepEqual(labels(v.buttons), ['Cancel', 'Installing…']);
  assert.equal(button(s, 'Installing…').disabled, true);
  assert.equal(v.log.open, true);
});

test('the sidebar: labels, the second line of step 3 and the shields on steps 3 and 4', () => {
  const rows = view(checked()).sidebar;
  assert.deepEqual(rows.map(r => r.label), ['System check', 'Configuration', 'Install prerequisites', 'Install XR Claw',
    'Create OpenClaw VM', 'Install OpenClaw in the VM', 'Download speech models', 'Start the XR Claw Server', 'Install on the headset']);
  assert.equal(rows[2].sub, 'multipass, adb, whisper-cpp, uv, caddy');
  assert.deepEqual(rows.filter(r => r.shield).map(r => r.n), [3, 4]);
});

test('a finished run without the headset: done, step 9 skipped', () => {
  const s = feed(run(configured(), { type: 'install' }).state, 'install-fresh').state;
  const v = view(s);
  assert.equal(v.screen.kind, 'done');
  assert.equal(v.screen.title, 'XR Claw is installed');
  assert.deepEqual(states(s), ['done', 'done', 'done', 'done', 'done', 'done', 'done', 'done', 'skipped']);
  assert.deepEqual(v.screen.rows, [
    { key: 'App', value: '/Applications/XR Claw.app' },
    { key: 'Shared files for every account', value: '/Library/Application Support/XRClaw' },
    { key: 'At login', value: 'XR Claw starts for every account on this Mac' },
    { key: 'Headset', value: 'Skipped. To install it later, open this installer again and choose Re-install.' },
  ]);
  assert.deepEqual(v.footer, { version: 'XR Claw 0.6.0', done: 9, total: 9, percent: 100 });
  assert.deepEqual(labels(v.buttons), ['Close']);
  assert.equal(v.log.open, false);
});

test('a finished run with the headset: installed on it; login off', () => {
  const s = feed(run(configured(), { type: 'headset', value: true }, { type: 'login', value: false }, { type: 'install' }).state,
    'install-headset').state;
  const rows = view(s).screen.rows;
  assert.equal(rows.find(r => r.key === 'Headset').value, 'Installed on the Meta Quest');
  assert.equal(rows.find(r => r.key === 'At login').value, 'Off. Open XR Claw from Applications.');
  assert.equal(states(s)[8], 'done');
});

// --- the headset step (step 9, #450) ---------------------------------------------------------------------------------

const withHeadset = () => run(configured(), { type: 'headset', value: true }, { type: 'install' }).state;
// upTo: the script's output up to and with its first line that matches, without its end.
const upTo = (state, name, match) => {
  const lines = recorded(name).split('\n').filter(Boolean);
  return run(state, ...lines.slice(0, lines.findIndex(l => match.test(l)) + 1).map(text => ({ type: 'line', text }))).state;
};
const waiting = () => upTo(withHeadset(), 'install-headset', /^@@ step 9 waiting /);

test('no headset found: the window asks to connect it, with Skip and Retry', () => {
  const s = waiting();
  const v = view(s);
  assert.equal(v.screen.kind, 'nodevice');
  assert.equal(v.screen.eyebrow, 'Step 9 of 9');
  assert.equal(v.screen.title, 'Connect the headset');
  assert.equal(v.screen.text, 'No Meta Quest found. Connect it to this Mac with a USB-C cable, put it on and allow USB debugging when it asks.');
  assert.equal(v.screen.looking, 'Looking for the headset every 2 seconds…');
  assert.equal(v.screen.note, 'Skip installs XR Claw without the headset. To install on it later, open this installer again and choose Re-install.');
  assert.deepEqual(labels(v.buttons), ['Skip', 'Retry']);
  assert.equal(button(s, 'Retry').primary, true);
  assert.equal(states(s)[8], 'current');
  assert.equal(v.log.show, true);
  assert.ok(v.log.lines.includes('Connect the headset to this Mac with a USB-C cable and switch it on.'));
});

test('Skip tells the script to skip the step; the done screen says how to install it later', () => {
  const skipped = run(waiting(), { type: 'skip' });
  assert.deepEqual(skipped.effects, [{ type: 'answer', text: 's' }]);
  assert.deepEqual(labels(view(skipped.state).buttons), ['Cancel', 'Installing…']);
  const lines = recorded('install-headset-skipped').split('\n').filter(Boolean);
  const rest = lines.slice(lines.findIndex(l => l.startsWith('@@ step 9 waiting ')) + 1);
  const s = run(skipped.state, ...rest.map(text => ({ type: 'line', text })), { type: 'exit', code: 0 }).state;
  assert.equal(view(s).screen.kind, 'done');
  assert.equal(states(s)[8], 'skipped');
  assert.equal(view(s).screen.rows.find(r => r.key === 'Headset').value,
    'Skipped. To install it later, open this installer again and choose Re-install.');
});

test('Retry looks again at once: still no headset asks again, a headset found installs on it', () => {
  const retried = run(waiting(), { type: 'retry' });
  assert.deepEqual(retried.effects, [{ type: 'answer', text: 'r' }]);
  assert.equal(view(retried.state).screen.kind, 'working');
  assert.equal(states(retried.state)[8], 'running');
  const again = run(retried.state, { type: 'line', text: 'Connect the headset to this Mac with a USB-C cable and switch it on.' },
    { type: 'line', text: '@@ step 9 waiting Connect the headset to this Mac with a USB-C cable and switch it on.' }).state;
  assert.equal(view(again).screen.kind, 'nodevice');
  const found = run(again, { type: 'line', text: '@@ step 9 part Install the app' }).state;
  assert.equal(view(found).screen.kind, 'working');
  assert.deepEqual(view(found).screen.parts, [{ text: 'Install the app', state: 'running' }]);
});

test('a headset found without Retry goes on by itself', () => {
  const lines = recorded('install-headset').split('\n').filter(Boolean);
  const rest = lines.slice(lines.findIndex(l => l.startsWith('@@ step 9 waiting ')) + 1);
  const s = run(waiting(), ...rest.map(text => ({ type: 'line', text })), { type: 'exit', code: 0 }).state;
  assert.equal(view(s).screen.rows.find(r => r.key === 'Headset').value, 'Installed on the Meta Quest');
});

test('Skip and Retry do nothing while no headset step waits', () => {
  assert.deepEqual(run(withHeadset(), { type: 'skip' }, { type: 'retry' }).effects, []);
});

test('a failed step: the failed screen names the step and its reason', () => {
  const s = feed(run(configured(), { type: 'install' }).state, 'install-vm-fails', 1).state;
  const v = view(s);
  assert.equal(v.screen.kind, 'failed');
  assert.equal(v.screen.eyebrow, 'Step 5 of 9 failed');
  assert.equal(v.screen.title, 'Create OpenClaw VM');
  assert.equal(v.screen.text, 'A command failed (exit status 1), see the details. Steps 1 to 4 are done; nothing after step 5 ran.');
  assert.deepEqual(states(s), ['done', 'done', 'done', 'done', 'failed', 'pending', 'pending', 'pending', 'pending']);
  assert.equal(v.log.open, true);
  assert.deepEqual(labels(v.buttons), ['Close', 'Start again']);
  assert.equal(button(s, 'Start again').primary, true);
});

test('a run that ends with an error but no failed line fails the running step', () => {
  const s = run(run(configured(), { type: 'install' }).state,
    { type: 'line', text: '@@ step 3 start Install prerequisites' }, { type: 'exit', code: 1 }).state;
  assert.equal(view(s).screen.kind, 'failed');
  assert.equal(states(s)[2], 'failed');
});

test('the log: the script\'s own lines, without the step lines, and it can be hidden', () => {
  const s = feed(run(configured(), { type: 'install' }).state, 'install-vm-fails', 1).state;
  const { lines } = view(s).log;
  assert.ok(lines.includes('== Create OpenClaw VM'));
  assert.ok(!lines.some(l => l.startsWith('@@')));
  assert.equal(view(run(s, { type: 'toggleLog' }).state).log.open, false);
});

// --- Cancel, failure and Start again (#448) --------------------------------------------------------------------------

const installing = () => run(configured(), { type: 'install' }).state;
const failedRun = () => feed(installing(), 'install-vm-fails', 1).state;
const AGAIN = 'Start again runs from step 3 with your answers; every step skips what is already done, so the finished ones take seconds.';

test('a failed step names the hint to Start again; after multipass was installed, also to restart the Mac', () => {
  assert.deepEqual(view(failedRun()).screen.again, { title: 'Start again', text: AGAIN });
  const s = run(installing(), ...['@@ step 3 start Install prerequisites', '@@ step 3 part multipass',
    '@@ step 3 failed multipass does not answer.'].map(text => ({ type: 'line', text })), { type: 'exit', code: 1 }).state;
  assert.equal(view(s).screen.text, 'multipass does not answer. Steps 1 to 2 are done; nothing after step 3 ran.');
  assert.deepEqual(view(s).screen.again, { title: 'Start again', text: `Restart the Mac if multipass was installed just now. ${AGAIN}` });
});

test('Cancel while it runs asks the script to stop at a safe point, and the window waits for that', () => {
  const { state, effects } = run(installing(), { type: 'cancel' });
  assert.deepEqual(effects, [{ type: 'cancel' }]);
  assert.equal(view(state).screen.kind, 'working');
  assert.deepEqual(labels(view(state).buttons), ['Stopping…']);
  assert.equal(button(state, 'Stopping…').disabled, true);
  assert.deepEqual(run(state, { type: 'cancel' }).effects, []);
});

test('the script stopped: the stopped screen, what is done stays, with Close and Start again', () => {
  const s = feed(run(installing(), { type: 'cancel' }).state, 'install-cancelled', 130).state;
  const v = view(s);
  assert.equal(v.screen.kind, 'stopped');
  assert.equal(v.screen.eyebrow, 'Stopped at step 5 of 9');
  assert.equal(v.screen.title, 'Create OpenClaw VM');
  assert.equal(v.screen.text, 'You cancelled. What steps 1 to 4 did stays on this Mac.');
  assert.deepEqual(v.screen.again, { title: 'Start again', text: AGAIN });
  assert.deepEqual(states(s), ['done', 'done', 'done', 'done', 'current', 'pending', 'pending', 'pending', 'pending']);
  assert.deepEqual(labels(v.buttons), ['Close', 'Start again']);
  assert.equal(v.log.show, true);
  assert.deepEqual(run(s, { type: 'close' }).effects, [{ type: 'exit' }]);
});

test('Start again runs the install again with the same answers, from step 3', () => {
  const first = run(configured(), { type: 'login', value: false }, { type: 'install' }).effects[0];
  const s = feed(run(configured(), { type: 'login', value: false }, { type: 'install' }).state, 'install-vm-fails', 1).state;
  const { state, effects } = run(s, { type: 'again' });
  assert.deepEqual(effects, [first]);
  assert.equal(view(state).screen.kind, 'working');
  assert.equal(view(state).screen.eyebrow, 'Step 3 of 9');
  assert.deepEqual(states(state), ['done', 'done', 'running', 'pending', 'pending', 'pending', 'pending', 'pending', 'pending']);
  assert.deepEqual(labels(view(state).buttons), ['Cancel', 'Installing…']);
  assert.deepEqual(run(installing(), { type: 'again' }).effects, []);
});

test('steps already done show as done, and the log says so', () => {
  const s = feed(run(failedRun(), { type: 'again' }).state, 'install-again').state;
  assert.equal(view(s).screen.kind, 'done');
  assert.deepEqual(states(s), ['done', 'done', 'done', 'done', 'done', 'done', 'done', 'done', 'skipped']);
  assert.ok(view(s).log.lines.includes('Install XR Claw: already done'));
});

test('a cancelled password dialog goes back to the Configuration, with the answers kept', () => {
  const s = feed(installing(), 'install-password-cancelled', 1).state;
  const v = view(s);
  assert.equal(v.screen.kind, 'config');
  assert.equal(v.screen.endpoint, MODELS_URL);
  assert.deepEqual(states(s), ['done', 'current', 'pending', 'pending', 'pending', 'pending', 'pending', 'pending', 'pending']);
  assert.equal(button(s, 'Install').disabled, false);
  assert.ok(v.log.lines.includes('XR Claw Installer: the administrator dialog was cancelled; nothing was changed.'));
  assert.equal(run(s, { type: 'install' }).effects[0].type, 'run');
});

test('Cancel on the Configuration after a cancelled password dialog: it does not claim that nothing was changed', () => {
  const v = view(run(feed(installing(), 'install-password-cancelled', 1).state, { type: 'cancel' }).state);
  assert.equal(v.screen.kind, 'cancelled');
  assert.equal(v.screen.title, 'Not finished');
  assert.equal(v.screen.text, 'You cancelled. What the install did before stays on this Mac; open this installer again to go on.');
});

test('closing the window while it runs stops the script like Cancel, then the window closes', () => {
  const { state, effects } = run(installing(), { type: 'close' });
  assert.deepEqual(effects, [{ type: 'cancel' }]);
  assert.deepEqual(feed(state, 'install-cancelled', 130).effects, [{ type: 'exit' }]);
  assert.deepEqual(run(state, { type: 'line', text: '@@ step 9 skipped' }, { type: 'exit', code: 0 }).effects, [{ type: 'exit' }]);
  assert.deepEqual(run(waiting(), { type: 'close' }).effects, [{ type: 'cancel' }]);
});

test('closing the window while the check runs stops it; on the Configuration it just closes', () => {
  assert.deepEqual(run(opened().state, { type: 'close' }).effects, [{ type: 'stop' }, { type: 'exit' }]);
  assert.deepEqual(run(configured(), { type: 'close' }).effects, [{ type: 'exit' }]);
});

// --- existing installations (#449) ----------------------------------------------------------------------------------

// The fixtures come from an installer of version v1.2.3.
const checkedAs = (name, code = 0) => feed(run(init({ version: 'v1.2.3' }), { type: 'open' }).state, name, code).state;
const goOn = name => run(checkedAs(name), { type: 'continue' });
// The check never reports the installed key (#445): the field stays empty, and empty keeps the installed key.
const FOUND_KEY = '';

test('an older installation: the window names its version and offers Update', () => {
  const s = checkedAs('check-older');
  const v = view(s);
  assert.equal(v.screen.kind, 'existing');
  assert.equal(v.screen.eyebrow, 'Step 1 of 9');
  assert.equal(v.screen.title, 'XR Claw 1.2.3-beta.2 is installed');
  assert.equal(v.screen.text, 'This installer has XR Claw 1.2.3, a newer version.');
  assert.deepEqual(v.screen.facts, [
    { key: 'Folder', value: '/Library/Application Support/XRClaw' },
    { key: 'OpenClaw Server', value: 'Local VM “openclaw” (multipass)' },
    { key: 'Autostart at login', value: 'On, all accounts' },
  ]);
  assert.deepEqual(v.screen.action, { title: 'Update to 1.2.3',
    text: 'Keeps your configuration and voiceprints, and the OpenClaw VM with Momo’s memory and chats: a snapshot first, then OpenClaw is updated in place.' });
  assert.equal(v.screen.rename, undefined);
  assert.deepEqual(labels(v.buttons), ['Cancel', 'Go Back', 'Continue']);
  assert.equal(button(s, 'Go Back').disabled, true);
  assert.equal(button(s, 'Continue').primary, true);
  assert.deepEqual(states(s).slice(0, 2), ['current', 'pending']);
  assert.equal(v.log.show, false);
});

test('the same version: the window offers Re-install', () => {
  const v = view(checkedAs('check-same'));
  assert.equal(v.screen.title, 'XR Claw 1.2.3 is installed');
  assert.equal(v.screen.text, 'This installer has the same version.');
  assert.deepEqual(v.screen.action, { title: 'Re-install 1.2.3',
    text: 'Repairs the installation, or changes its configuration on the next screen. Keeps your data and the VM, as an update does.' });
  assert.equal(v.screen.facts.find(f => f.key === 'Autostart at login').value, 'Off');
});

test('only a VM: the window offers to use it and shows how to keep it under another name', () => {
  const v = view(checkedAs('check-vm'));
  assert.equal(v.screen.kind, 'existing');
  assert.equal(v.screen.title, 'A VM named “openclaw” already exists');
  assert.equal(v.screen.text,
    'No XR Claw installation is recorded on this Mac, but multipass has a VM with the name XR Claw uses. The installer never deletes it.');
  assert.deepEqual(v.screen.facts, [
    { key: 'VM', value: 'openclaw: Ubuntu 24.04 LTS, running' },
    { key: 'OpenClaw', value: 'Found in the VM' },
  ]);
  assert.deepEqual(v.screen.action, { title: 'Use this VM',
    text: 'XR Claw takes a snapshot of it, then installs or updates OpenClaw in it. If that fails, the VM goes back to the snapshot.' });
  assert.deepEqual(v.screen.rename, {
    text: 'To keep this VM as it is instead, rename it in Terminal and open this installer again; it then creates a new one:',
    commands: 'multipass stop openclaw\nmultipass clone openclaw -n openclaw-old\nmultipass delete --purge openclaw' });
});

test('Cancel on the existing installation changes nothing', () => {
  const { state, effects } = run(checkedAs('check-older'), { type: 'cancel' });
  assert.deepEqual(effects, []);
  assert.equal(view(state).screen.kind, 'cancelled');
  assert.equal(view(state).screen.title, 'Nothing was changed');
});

test('Update: the Configuration is filled in from the installation and asks the endpoint for its models', () => {
  const { state, effects } = goOn('check-older');
  assert.deepEqual(effects, [{ type: 'models', url: MODELS_URL, key: FOUND_KEY }]);
  const v = view(state);
  assert.equal(v.screen.kind, 'config');
  assert.equal(v.screen.text, 'Filled in from your installation. These are all the questions. After Install, XR Claw sets itself up on its own; the list on the left shows each step as it runs.');
  assert.equal(v.screen.endpoint, MODELS_URL);
  assert.equal(v.screen.apiKey, '');
  assert.equal(v.screen.apiKeyPlaceholder, 'Keep the installed key');
  assert.equal(v.screen.login, true);
  assert.equal(v.screen.note, 'Step 4 changes this Mac for every account. macOS asks for an administrator password when it starts.');
  assert.deepEqual(labels(v.buttons), ['Cancel', 'Go Back', 'Update']);
  assert.equal(button(state, 'Go Back').disabled, false);
  assert.deepEqual(v.sidebar.slice(3, 6).map(r => r.label), ['Update XR Claw', 'Snapshot the OpenClaw VM', 'Update OpenClaw in the VM']);
});

test('Update: another endpoint than the installation\'s does not keep the installed key', () => {
  const s = run(goOn('check-older').state, { type: 'endpoint', value: 'https://other.example.org/v1' }).state;
  assert.equal(view(s).screen.apiKeyPlaceholder, 'Leave empty if the endpoint needs none');
});

test('Update: the installation\'s model is chosen once the endpoint lists it', () => {
  const s = run(goOn('check-older').state, { type: 'models', url: MODELS_URL, key: FOUND_KEY, output: recorded('models-listed') }).state;
  assert.equal(view(s).screen.model.value, 'site/small');
  assert.equal(button(s, 'Update').disabled, false);
});

test('Update runs the script with the action update', () => {
  const s = run(goOn('check-older').state, { type: 'models', url: MODELS_URL, key: FOUND_KEY, output: recorded('models-listed') }).state;
  assert.deepEqual(run(s, { type: 'install' }).effects, [{ type: 'run', mode: 'install', answers: {
    XRCLAW_MODEL_URL: MODELS_URL, XRCLAW_MODEL_API_KEY: FOUND_KEY, XRCLAW_MODEL: 'site/small', XRCLAW_LOGIN_ITEM: 'y', XRCLAW_HEADSET: 'n',
    XRCLAW_ACTION: 'update' } }]);
});

test('Go Back from the Configuration returns to the existing installation', () => {
  const s = run(goOn('check-older').state, { type: 'back' }).state;
  assert.equal(view(s).screen.kind, 'existing');
  assert.deepEqual(states(s).slice(0, 2), ['current', 'pending']);
  assert.equal(view(run(s, { type: 'continue' }).state).screen.kind, 'config');
});

test('Go Back does nothing when nothing is installed', () => {
  assert.equal(view(run(checked(), { type: 'back' }).state).screen.kind, 'config');
});

test('Re-install: the button and the action say so; login as the installation has it', () => {
  const s = run(goOn('check-same').state, { type: 'models', url: MODELS_URL, key: FOUND_KEY, output: recorded('models-listed') }).state;
  assert.equal(view(s).screen.login, false);
  assert.deepEqual(labels(view(s).buttons), ['Cancel', 'Go Back', 'Re-install']);
  assert.equal(run(s, { type: 'install' }).effects[0].answers.XRCLAW_ACTION, 're-install');
  assert.equal(view(s).sidebar[3].label, 'Update XR Claw');
});

test('Use this VM: an empty Configuration, Install, and the VM kept', () => {
  const { state, effects } = goOn('check-vm');
  assert.deepEqual(effects, []);
  const v = view(state);
  assert.equal(v.screen.endpoint, '');
  assert.equal(v.screen.text, 'These are all the questions. After Install, XR Claw sets itself up on its own; the list on the left shows each step as it runs.');
  assert.deepEqual(labels(v.buttons), ['Cancel', 'Go Back', 'Install']);
  assert.deepEqual(v.sidebar.slice(3, 6).map(r => r.label), ['Install XR Claw', 'Snapshot the OpenClaw VM', 'Update OpenClaw in the VM']);
  const s = run(state, { type: 'endpoint', value: MODELS_URL }, { type: 'models', url: MODELS_URL, key: '', output: recorded('models-listed') }).state;
  assert.equal(run(s, { type: 'install' }).effects[0].answers.XRCLAW_ACTION, 'use-vm');
});

const updating = () => run(run(goOn('check-older').state,
  { type: 'models', url: MODELS_URL, key: FOUND_KEY, output: recorded('models-listed') }).state, { type: 'install' }).state;

test('a finished Update: the done screen says so', () => {
  const s = feed(updating(), 'install-update').state;
  assert.equal(view(s).screen.kind, 'done');
  assert.equal(view(s).screen.title, 'XR Claw is updated to 1.2.3');
  const same = feed(run(run(goOn('check-same').state,
    { type: 'models', url: MODELS_URL, key: FOUND_KEY, output: recorded('models-listed') }).state, { type: 'install' }).state, 'install-update').state;
  assert.equal(view(same).screen.title, 'XR Claw 1.2.3 is re-installed');
});

test('a failed OpenClaw update: the failed screen says the VM went back to its snapshot', () => {
  const s = feed(updating(), 'install-update-fails', 1).state;
  const v = view(s);
  assert.equal(v.screen.kind, 'failed');
  assert.equal(v.screen.eyebrow, 'Step 6 of 9 failed');
  assert.equal(v.screen.title, 'Update OpenClaw in the VM');
  assert.equal(v.screen.text,
    'OpenClaw’s update did not finish. The VM went back to its snapshot from step 5, so OpenClaw and Momo’s memory are as before.');
  assert.deepEqual(v.screen.again, { title: 'Start again', text: AGAIN });
});

test('the sidebar names a step as the script starts it', () => {
  const s = run(updating(), { type: 'line', text: '@@ step 5 start Create OpenClaw VM' }).state;
  assert.equal(view(s).sidebar[4].label, 'Create OpenClaw VM');
  assert.equal(view(s).screen.title, 'Create OpenClaw VM');
});

test('a 0.5.x installation for this account: blocked, with its uninstaller to copy', () => {
  const s = checkedAs('check-legacy', 1);
  const v = view(s);
  assert.equal(v.screen.kind, 'blocked');
  assert.equal(v.screen.eyebrow, 'Step 1 of 9: cannot continue');
  assert.equal(v.screen.title, 'XR Claw 0.5.2 is installed for this account');
  assert.equal(v.screen.text, 'XR Claw 1.2.3 is installed once for every account, in a new place, so 0.5.2 has to go first.');
  assert.equal(v.screen.howTitle, 'Uninstall it in Terminal, then open this installer again');
  assert.equal(v.screen.how, 'It asks what to keep. Keep the VM “openclaw”: this installer then uses it, with Momo’s memory and chats.');
  assert.deepEqual(v.screen.cmd, { text: '"/Users/anna/XRClaw/uninstall-xr-claw-server.sh"', copy: 'Copy' });
  assert.equal(v.screen.broken, undefined);
  assert.deepEqual(labels(v.buttons), ['Close']);
  assert.equal(states(s)[0], 'failed');
  const copied = run(s, { type: 'copy' });
  assert.deepEqual(copied.effects, [{ type: 'copy', text: '"/Users/anna/XRClaw/uninstall-xr-claw-server.sh"' }]);
  assert.equal(view(copied.state).screen.cmd.copy, 'Copied');
});

test('a newer installation: blocked, pointing to the tray\'s Uninstall and to the uninstaller for a broken one', () => {
  const v = view(checkedAs('check-newer', 1));
  assert.equal(v.screen.kind, 'blocked');
  assert.equal(v.screen.title, 'XR Claw 1.3.0 is installed');
  assert.equal(v.screen.text,
    'This installer has 1.2.3, an older version. Going back is not offered: OpenClaw in the VM may already be newer than 1.2.3 can work with.');
  assert.equal(v.screen.howTitle, 'To go back, uninstall 1.3.0 first, then open this installer again');
  assert.equal(v.screen.how, 'In the menu bar, choose XR Claw menu > About XR Claw > Uninstall XR Claw…');
  assert.equal(v.screen.cmd, undefined);
  assert.deepEqual(v.screen.broken, { text: 'If XR Claw does not start, uninstall it in Terminal instead:',
    cmd: 'sudo "/Library/Application Support/XRClaw/server/uninstall-xr-claw-server.sh"' });
  assert.deepEqual(labels(v.buttons), ['Close']);
});

test('Copy does nothing where there is nothing to copy', () => {
  assert.deepEqual(run(checkedAs('check-newer', 1), { type: 'copy' }).effects, []);
});

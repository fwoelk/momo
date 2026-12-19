// The installer window's model (#447, #445, ADR 0035): pure, no I/O, after tray-model.mjs. Two functions over one state value:
//   reduce(state, event) -> { state, effects }   effects are data that the window performs
//   view(state)          -> { sidebar, screen, buttons, footer, log }
// Events: { type: 'open' } when the window opens; { type: 'line', text } for each line the installer script prints and
// { type: 'exit', code } when it ends; { type: 'models', url, key, output } for the output of its models mode; the user's input
// (endpoint, apiKey, model, login, headset, install, cancel, close, again, skip, retry, toggleLog, continue, back, copy). close is also the window's own
// close button: during a run it stops the script like Cancel, and the window closes when the script has ended (#448).
// Effects: { type: 'run', mode: 'check' } | { type: 'run', mode: 'install', answers } (answers are the XRCLAW_* variables of the
// script, never arguments); { type: 'models', url, key }; { type: 'stop' } (ends the check that runs, at once); { type: 'cancel' }
// (asks the install that runs to stop at its next safe point, #448); { type: 'exit' } (the window);
// { type: 'answer', text } (a line on the input of the script that runs: "s" skips the headset step, another line looks again);
// { type: 'copy', text } (to the clipboard).
// Phases and how one leads to another: checking -> config -> running -> done; checking -> blocked; checking | config -> cancelled;
// running -> failed; running -> nodevice (step 9 waits for the headset) -> running on Skip, Retry or a headset found;
// running -> stopped (Cancel); failed | stopped -> running (Start again: the same answers, every step skips what is done);
// running -> config (a password dialog cancelled, #448). An existing installation (#449): checking -> existing (older: Update,
// same: Re-install, only a VM: Use this VM) -> config, and back; checking -> blocked (newer, or 0.5.x for this account).

const TOTAL = 9;
const STEPS = [
  { n: 1, label: 'System check', text: 'XR Claw checks that this Mac can run it and looks for an earlier installation.', parts: 6 },
  { n: 2, label: 'Configuration' },
  { n: 3, label: 'Install prerequisites', sub: 'multipass, adb, whisper-cpp, uv, caddy', shield: true, parts: 5,
    text: 'Homebrew installs what is missing. multipass’s own installer needs your password, so Homebrew asks for it.' },
  { n: 4, label: 'Install XR Claw', shield: true, parts: 5, text: 'Changes this Mac for every account.',
    update: { label: 'Update XR Claw' } },
  { n: 5, label: 'Create OpenClaw VM', parts: 3,
    text: 'An Ubuntu 24.04 VM with 4 CPUs, 4 GB of memory and a 10 GB disk, reachable from every account.',
    keep: { label: 'Snapshot the OpenClaw VM', parts: 4,
      text: 'Keeps the VM. multipass takes a snapshot of it first; if the update of OpenClaw fails, the VM goes back to it.' } },
  { n: 6, label: 'Install OpenClaw in the VM', text: 'Installs OpenClaw in the VM and connects it to your LLM endpoint.',
    keep: { label: 'Update OpenClaw in the VM',
      text: 'Updates OpenClaw, the XR Claw plugin and the persona core in place. The configuration, the token, the chats and Momo’s memory stay.' } },
  { n: 7, label: 'Download speech models',
    text: 'The Whisper and Silero VAD models and the Python packages of the XR Claw Server, downloaded once and shared by every account.',
    keep: { text: 'Downloads only the models and Python packages that are missing or changed.' } },
  { n: 8, label: 'Start the XR Claw Server',
    text: 'Starts the XR Claw Server and its reverse proxy in Wi-Fi mode; its icon appears in the menu bar.' },
  { n: 9, label: 'Install on the headset', parts: 2,
    text: 'Installs XR Claw on the Meta Quest connected by cable. Other XR Claw versions on it stay.' },
];
const LOG_LINES = 400;
// The action the window offers for what the system check found (#449), as XRCLAW_ACTION of the script.
const ACTIONS = { older: 'update', same: 're-install', vm: 'use-vm' };
const URL_LIKE = /^https?:\/\/[^\s/]{3,}/;
// A version as the window shows it: without the leading v of git describe.
const bare = version => version.replace(/^v/, '');

export const init = (options = {}) => ({
  version: bare(options.version ?? ''),
  phase: 'checking',        // checking | existing | blocked | config | cancelled | running | nodevice | stopped | failed | done
  step: 1,                  // the step the window is at
  steps: Object.fromEntries(STEPS.map(s => [s.n, { state: 'pending', parts: [] }])),   // pending | running | done | failed | skipped
  verdict: null,            // what the system check found: nothing | older | same | newer | legacy | vm
  installed: { version: '', facts: {} },   // the existing installation: its version and what the check says of it (folder, vm, ...)
  found: {},                // the answers of the existing installation, as XRCLAW_* variables (never its API key)
  action: 'install',        // install | update | re-install | use-vm
  copied: false,            // the blocked screen's command was copied
  reason: '',               // why the check blocked or a step failed
  answers: null,            // the install's answers, for Start again
  stopping: false,          // Cancel asked the script to stop; it has not yet
  closing: false,           // the window closes when the script has ended
  cancelled: null,          // how the run ended early: 'stop' (Cancel) or 'password' (a password dialog cancelled)
  multipassNew: false,      // step 3 installed multipass in this window
  log: [],
  logOpen: true,
  endpoint: '', apiKey: '',
  models: { status: 'none', list: [], error: '' },   // none | asking | listed | failed, for the endpoint and key typed
  model: '',
  login: true,
  headset: false,
});

const none = s => ({ state: s, effects: [] });
const withStep = (s, n, o) => ({ ...s, steps: { ...s.steps, [n]: { ...s.steps[n], ...o } } });
const logged = (s, text) => ({ ...s, log: [...s.log, text].slice(-LOG_LINES) });

// A step line of the script: "@@ step <n> start|part|result|waiting|done|already done|failed|skipped|cancelled [<text>]".
function stepLine(s, n, event, text) {
  const parts = s.steps[n].parts;
  if (event === 'waiting') return s.phase === 'running' ? { ...s, phase: 'nodevice', step: n } : s;
  if (s.phase === 'nodevice') s = { ...s, phase: 'running' };   // found, skipped or failed
  switch (event) {
    case 'start': return withStep({ ...s, step: n }, n, { state: 'running', parts: [], title: text });
    case 'part': return withStep({ ...s, multipassNew: s.multipassNew || (n === 3 && text === 'multipass') }, n,
      { parts: [...parts.map(p => ({ ...p, done: true })), { text, done: false }] });
    case 'already': return withStep(logged(s, `${stepFor(s, n).label}: already done`), n, { state: 'done', parts: parts.map(p => ({ ...p, done: true })) });
    case 'cancelled': return withStep({ ...s, step: n, cancelled: text === 'password' ? 'password' : 'stop' }, n, { state: 'pending' });
    case 'result': return logged(s, text.replace(/^(ok|warn) /, (m, kind) => kind === 'warn' ? 'Warning: ' : ''));
    case 'done': return withStep(s, n, { state: 'done', parts: parts.map(p => ({ ...p, done: true })) });
    case 'skipped': return withStep(s, n, { state: 'skipped' });
    case 'failed': return withStep({ ...logged(s, text), step: n, reason: text }, n, { state: 'failed' });
    default: return s;
  }
}

function line(s, text) {
  const step = /^@@ step (\d+) (\w+) ?(.*)$/.exec(text);
  if (step) return stepLine(s, Number(step[1]), step[2], step[3]);
  const verdict = /^@@ existing (\w+) ?(.*)$/.exec(text);
  if (verdict) return { ...s, verdict: verdict[1], installed: { ...s.installed, version: bare(verdict[2]) } };
  const fact = /^@@ installed (\w+) (.*)$/.exec(text);
  if (fact) return { ...s, installed: { ...s.installed, facts: { ...s.installed.facts, [fact[1]]: fact[2] } } };
  const found = /^@@ answer (\w+) ?(.*)$/.exec(text);
  if (found) return { ...s, found: { ...s.found, [found[1]]: found[2] } };
  if (text.startsWith('@@ ')) return s;
  return logged(s, text);
}

// The script has ended: what comes next follows from the phase and what it reported.
function exit(s, code) {
  if (s.phase === 'checking') {
    if (code === 0 && s.verdict === 'nothing') return none(withStep({ ...s, phase: 'config', step: 2 }, 2, { state: 'running' }));
    if (code === 0 && ACTIONS[s.verdict]) return none({ ...s, phase: 'existing', step: 1 });
    const reason = s.reason || s.log.findLast(l => l.trim()) || `The system check ended with exit status ${code}.`;
    return none(withStep({ ...s, phase: 'blocked', step: 1, reason }, 1, { state: 'failed' }));
  }
  if (s.phase === 'running' || s.phase === 'nodevice') {
    if (s.closing) return { state: { ...s, stopping: false }, effects: [{ type: 'exit' }] };
    if (s.cancelled === 'password') return none(withStep({ ...reset(s), phase: 'config', step: 2 }, 2, { state: 'running' }));
    if (s.cancelled === 'stop') return none({ ...s, phase: 'stopped', stopping: false });
    const failed = STEPS.find(st => s.steps[st.n].state === 'failed');
    if (code === 0 && !failed) return none({ ...s, phase: 'done', logOpen: false });
    const n = failed?.n ?? s.step;
    const reason = s.reason || `A command failed (exit status ${code}), see the details.`;
    return none(withStep({ ...s, phase: 'failed', step: n, reason, logOpen: true }, n, { state: 'failed' }));
  }
  return none(s);
}

// The endpoint or key changed: the model list waits for the endpoint's answer to them.
function endpointChanged(s) {
  if (!URL_LIKE.test(s.endpoint)) return none({ ...s, models: { status: 'none', list: [], error: '' }, model: '' });
  return { state: { ...s, models: { status: 'asking', list: [], error: '' }, model: '' },
    effects: [{ type: 'models', url: s.endpoint, key: s.apiKey }] };
}

function modelsAnswer(s, a) {
  if (s.phase !== 'config' || a.url !== s.endpoint || a.key !== s.apiKey) return none(s);
  const lines = a.output.split('\n');
  const list = lines.map(l => /^@@ model (.+)$/.exec(l)?.[1]).filter(Boolean);
  const model = list.includes(s.found.XRCLAW_MODEL) ? s.found.XRCLAW_MODEL : list[0];   // the installation's, if listed
  if (list.length) return none({ ...s, models: { status: 'listed', list, error: '' }, model });
  const failed = lines.map(l => /^@@ models failed (.+)$/.exec(l)?.[1]).find(Boolean) ?? 'the endpoint lists no models';
  return none({ ...s, models: { status: 'failed', list: [], error: failed[0].toUpperCase() + failed.slice(1) }, model: '' });
}

const canInstall = s => s.phase === 'config' && s.models.status === 'listed' && s.models.list.includes(s.model);

// The steps of the install back to pending, for another run.
const reset = s => ({ ...s, reason: '', stopping: false, cancelled: null,
  steps: { ...s.steps, ...Object.fromEntries(STEPS.filter(st => st.n >= 3).map(st => [st.n, { state: 'pending', parts: [] }])) } });

// The install from step 3, with the answers given.
function runInstall(s, answers) {
  const state = withStep(withStep({ ...reset(s), phase: 'running', step: 3, logOpen: true, answers }, 2, { state: 'done' }), 3, { state: 'running' });
  return { state, effects: [{ type: 'run', mode: 'install', answers }] };
}

function install(s) {
  if (!canInstall(s)) return none(s);
  return runInstall(s, { XRCLAW_MODEL_URL: s.endpoint, XRCLAW_MODEL_API_KEY: s.apiKey, XRCLAW_MODEL: s.model,
    XRCLAW_LOGIN_ITEM: s.login ? 'y' : 'n', XRCLAW_HEADSET: s.headset ? 'y' : 'n', XRCLAW_ACTION: s.action });
}

// Continue on the existing installation: its action, and for Update and Re-install the Configuration filled in from it.
function proceed(s) {
  if (s.phase !== 'existing') return none(s);
  const action = ACTIONS[s.verdict];
  const state = withStep({ ...s, phase: 'config', step: 2, action }, 2, { state: 'running' });
  if (action === 'use-vm') return none(state);
  return endpointChanged({ ...state, endpoint: s.found.XRCLAW_MODEL_URL ?? '', apiKey: '',
    login: s.installed.facts.autostart !== 'off' });
}

// Go Back from the Configuration to the existing installation.
const back = s => s.phase === 'config' && ACTIONS[s.verdict]
  ? none(withStep({ ...s, phase: 'existing', step: 1, action: 'install' }, 2, { state: 'pending' })) : none(s);

// Copy the blocked screen's command.
function copy(s) {
  const cmd = blocked(s)?.cmd;
  return cmd ? { state: { ...s, copied: true }, effects: [{ type: 'copy', text: cmd.text }] } : none(s);
}

// Start again: the same run with the same answers; every step skips what it finds done.
const again = s => ['failed', 'stopped'].includes(s.phase)
  ? runInstall(logged(s, 'Start again from step 3 with the same answers.'), s.answers) : none(s);

function cancel(s) {
  if (s.phase === 'checking') return { state: { ...s, phase: 'cancelled', logOpen: false }, effects: [{ type: 'stop' }] };
  if (s.phase === 'config' || s.phase === 'existing') return none({ ...s, phase: 'cancelled', logOpen: false });
  if ((s.phase === 'running' || s.phase === 'nodevice') && !s.stopping) {
    return { state: { ...s, phase: 'running', stopping: true }, effects: [{ type: 'cancel' }] };
  }
  return none(s);
}

// Close, or the window's close button: a check that runs ends at once, an install stops at its next safe point first.
function close(s) {
  if (s.phase === 'checking') return { state: { ...s, phase: 'cancelled' }, effects: [{ type: 'stop' }, { type: 'exit' }] };
  if (s.phase === 'running' || s.phase === 'nodevice') {
    const { state, effects } = cancel(s);
    return { state: { ...state, closing: true }, effects };
  }
  return { state: s, effects: [{ type: 'exit' }] };
}

// Skip or Retry while the headset step waits: a line to the script, which goes on by itself.
const answer = (s, text) => s.phase === 'nodevice' ? { state: { ...s, phase: 'running' }, effects: [{ type: 'answer', text }] } : none(s);

export function reduce(s, a) {
  switch (a.type) {
    case 'open': return { state: withStep(s, 1, { state: 'running' }), effects: [{ type: 'run', mode: 'check' }] };
    case 'line': return none(line(s, a.text));
    case 'exit': return exit(s, a.code);
    case 'endpoint': return s.phase === 'config' && a.value !== s.endpoint ? endpointChanged({ ...s, endpoint: a.value.trim() }) : none(s);
    case 'apiKey': return s.phase === 'config' && a.value !== s.apiKey ? endpointChanged({ ...s, apiKey: a.value }) : none(s);
    case 'models': return modelsAnswer(s, a);
    case 'model': return none(s.phase === 'config' && s.models.list.includes(a.value) ? { ...s, model: a.value } : s);
    case 'login': return none(s.phase === 'config' ? { ...s, login: Boolean(a.value) } : s);
    case 'headset': return none(s.phase === 'config' ? { ...s, headset: Boolean(a.value) } : s);
    case 'install': return install(s);
    case 'cancel': return cancel(s);
    case 'close': return close(s);
    case 'again': return again(s);
    case 'skip': return answer(s, 's');
    case 'retry': return answer(s, 'r');
    case 'toggleLog': return none({ ...s, logOpen: !s.logOpen });
    case 'continue': return proceed(s);
    case 'back': return back(s);
    case 'copy': return copy(s);
    default: return none(s);
  }
}

// --- view -----------------------------------------------------------------------------------------------------------

const stepOf = n => STEPS[n - 1];
// keeps: the run keeps the VM (Update, Re-install, Use this VM); updates: it replaces an installation (Update, Re-install).
const keeps = s => s.action !== 'install';
const updates = s => s.action === 'update' || s.action === 're-install';
// A step as this run has it: the variant of its action; the label the script started it with.
function stepFor(s, n) {
  const st = stepOf(n);
  const variant = (updates(s) && st.update) || (keeps(s) && st.keep) || {};
  return { ...st, ...variant, label: s.steps[n].title || variant.label || st.label };
}

function sidebarState(s, n) {
  const st = s.steps[n].state;
  if (n === s.step && ['config', 'cancelled', 'nodevice', 'stopped', 'existing'].includes(s.phase)) return 'current';
  return st;
}

function parts(s, n) {
  const list = s.steps[n].parts;
  const running = s.steps[n].state === 'running';
  return list.map(p => ({ text: p.text, state: p.done ? 'done' : running ? 'running' : 'pending' }));
}

// The step's progress, from its parts: those done of those it reports or the ones it is known to have, whichever is more.
function progress(s, n) {
  const step = s.steps[n];
  if (step.state === 'done' || step.state === 'skipped') return 100;
  const known = Math.max(step.parts.length, stepFor(s, n).parts ?? 1);
  return Math.round(100 * step.parts.filter(p => p.done).length / known);
}

const AGAIN = 'Start again runs from step 3 with your answers; every step skips what is already done, so the finished ones take seconds.';
// The script's reason as a sentence of the window: capitalised (not a tool's name), with a full stop; the details are below, not above.
const sentence = text => {
  const t = text.replace(/, see above$/, ', see the details').replace(/\.$/, '');
  return /^(multipass|adb|uv|caddy|whisper-cpp)\b/.test(t) ? `${t}.` : `${t[0]?.toUpperCase() ?? ''}${t.slice(1)}.`;
};

const btn = (label, action, o = {}) => ({ label, action, primary: false, disabled: false, ...o });

const RENAME = 'multipass stop openclaw\nmultipass clone openclaw -n openclaw-old\nmultipass delete --purge openclaw';

// The existing installation that the window offers an action for (#449).
function existing(s) {
  const was = s.installed.version, mine = s.version, f = s.installed.facts;
  const title = was ? `XR Claw ${was} is installed` : 'XR Claw is installed';
  const base = { kind: 'existing', eyebrow: `Step 1 of ${TOTAL}` };
  const facts = [
    { key: 'Folder', value: f.folder ?? '' },
    { key: 'OpenClaw Server', value: f.vm && f.vm !== 'none' ? 'Local VM “openclaw” (multipass)' : 'No VM “openclaw”' },
    { key: 'Autostart at login', value: f.autostart === 'on' ? 'On, all accounts' : 'Off' },
  ];
  if (s.verdict === 'older') {
    return { ...base, title, text: `This installer has XR Claw ${mine}, a newer version.`, facts, action: { title: `Update to ${mine}`,
      text: 'Keeps your configuration and voiceprints, and the OpenClaw VM with Momo’s memory and chats: a snapshot first, then OpenClaw is updated in place.' } };
  }
  if (s.verdict === 'same') {
    return { ...base, title, text: 'This installer has the same version.', facts, action: { title: `Re-install ${mine}`,
      text: 'Repairs the installation, or changes its configuration on the next screen. Keeps your data and the VM, as an update does.' } };
  }
  const openclaw = f.openclaw === 'none' ? 'Not found in the VM' : f.openclaw === 'unknown' ? 'Not looked for: the VM does not run' : 'Found in the VM';
  return { ...base, title: 'A VM named “openclaw” already exists',
    text: 'No XR Claw installation is recorded on this Mac, but multipass has a VM with the name XR Claw uses. The installer never deletes it.',
    facts: [{ key: 'VM', value: `openclaw: ${f.release ?? ''}, ${(f.vm ?? '').toLowerCase()}` }, { key: 'OpenClaw', value: openclaw }],
    action: { title: 'Use this VM',
      text: 'XR Claw takes a snapshot of it, then installs or updates OpenClaw in it. If that fails, the VM goes back to the snapshot.' },
    rename: { text: 'To keep this VM as it is instead, rename it in Terminal and open this installer again; it then creates a new one:',
      commands: RENAME } };
}

// The blocked screen of an installation that has to go first (#449): one of 0.5.x for this account, or a newer one.
function blocked(s) {
  if (s.phase !== 'blocked') return null;
  const was = s.installed.version, mine = s.version, f = s.installed.facts;
  const base = { kind: 'blocked', eyebrow: `Step 1 of ${TOTAL}: cannot continue` };
  if (s.verdict === 'legacy') {
    return { ...base, title: `XR Claw ${was} is installed for this account`,
      text: `XR Claw ${mine} is installed once for every account, in a new place, so ${was} has to go first.`,
      howTitle: 'Uninstall it in Terminal, then open this installer again',
      how: 'It asks what to keep. Keep the VM “openclaw”: this installer then uses it, with Momo’s memory and chats.',
      cmd: { text: f.uninstaller ?? '', copy: s.copied ? 'Copied' : 'Copy' } };
  }
  if (s.verdict === 'newer') {
    return { ...base, title: `XR Claw ${was} is installed`,
      text: `This installer has ${mine}, an older version. Going back is not offered: OpenClaw in the VM may already be newer than ${mine} can work with.`,
      howTitle: `To go back, uninstall ${was} first, then open this installer again`,
      how: 'In the menu bar, choose XR Claw menu > About XR Claw > Uninstall XR Claw…',
      broken: { text: 'If XR Claw does not start, uninstall it in Terminal instead:', cmd: f.uninstaller ?? '' } };
  }
  return { ...base, title: 'XR Claw cannot be installed on this Mac', text: s.reason };
}

function screen(s) {
  const step = stepFor(s, s.step);
  switch (s.phase) {
    case 'checking': case 'running':
      return { kind: 'working', eyebrow: `Step ${s.step} of ${TOTAL}`, title: step.label, text: step.text ?? '',
        parts: parts(s, s.step), progress: progress(s, s.step) };
    case 'blocked': return blocked(s);
    case 'existing': return existing(s);
    case 'config': {
      const { status, list, error } = s.models;
      return { kind: 'config', eyebrow: `Step 2 of ${TOTAL}`, title: 'Configuration',
        text: `${updates(s) ? 'Filled in from your installation. ' : ''}These are all the questions. After Install, XR Claw sets itself up on its own; the list on the left shows each step as it runs.`,
        endpoint: s.endpoint, apiKey: s.apiKey,
        // The check never reads the installed key (#445): left empty, the installation's endpoint keeps it.
        apiKeyPlaceholder: updates(s) && s.endpoint === s.found.XRCLAW_MODEL_URL ? 'Keep the installed key' : 'Leave empty if the endpoint needs none',
        model: { disabled: status !== 'listed', options: list, value: s.model,
          placeholder: status === 'listed' ? '' : status === 'asking' ? 'Asking the endpoint…' : status === 'failed' ? error : 'Listed once the endpoint answers' },
        login: s.login, headset: s.headset,
        note: keeps(s) ? 'Step 4 changes this Mac for every account. macOS asks for an administrator password when it starts.'
          : 'Two steps ask for a password: step 3, Homebrew’s, to install multipass; step 4, macOS’s, to change this Mac for every account.' };
    }
    case 'cancelled':
      // After a run (a password dialog cancelled, back to the Configuration), its steps may have changed this Mac.
      if (s.answers) return { kind: 'cancelled', eyebrow: 'Cancelled', title: 'Not finished',
        text: 'You cancelled. What the install did before stays on this Mac; open this installer again to go on.' };
      return { kind: 'cancelled', eyebrow: 'Cancelled', title: [null, 'nothing'].includes(s.verdict) ? 'XR Claw is not installed' : 'Nothing was changed',
        text: 'You cancelled before any change. Nothing on this Mac was changed.' };
    case 'nodevice':
      return { kind: 'nodevice', eyebrow: `Step ${s.step} of ${TOTAL}`, title: 'Connect the headset',
        text: 'No Meta Quest found. Connect it to this Mac with a USB-C cable, put it on and allow USB debugging when it asks.',
        looking: 'Looking for the headset every 2 seconds…',
        note: 'Skip installs XR Claw without the headset. To install on it later, open this installer again and choose Re-install.' };
    case 'failed':
      return { kind: 'failed', eyebrow: `Step ${s.step} of ${TOTAL} failed`, title: step.label,
        // A failed update of OpenClaw says itself what became of the VM (its snapshot): nothing to add.
        text: keeps(s) && s.step === 6 ? sentence(s.reason)
          : `${sentence(s.reason)} Steps 1 to ${s.step - 1} are done; nothing after step ${s.step} ran.`,
        parts: parts(s, s.step),
        again: { title: 'Start again', text: (s.multipassNew ? 'Restart the Mac if multipass was installed just now. ' : '') + AGAIN } };
    case 'stopped':
      return { kind: 'stopped', eyebrow: `Stopped at step ${s.step} of ${TOTAL}`, title: step.label,
        text: `You cancelled. What steps 1 to ${s.step - 1} did stays on this Mac.`, again: { title: 'Start again', text: AGAIN } };
    case 'done':
      return { kind: 'done', title: s.action === 'update' ? `XR Claw is updated to ${s.version}`
        : s.action === 're-install' ? `XR Claw ${s.version} is re-installed` : 'XR Claw is installed', text: 'The XR Claw Server runs; its icon is in the menu bar.', rows: [
        { key: 'App', value: '/Applications/XR Claw.app' },
        { key: 'Shared files for every account', value: '/Library/Application Support/XRClaw' },
        { key: 'At login', value: s.login ? 'XR Claw starts for every account on this Mac' : 'Off. Open XR Claw from Applications.' },
        { key: 'Headset', value: s.steps[9].state === 'done' ? 'Installed on the Meta Quest'
          : 'Skipped. To install it later, open this installer again and choose Re-install.' },
      ] };
    default: return { kind: s.phase };
  }
}

function buttons(s) {
  switch (s.phase) {
    case 'checking': return [btn('Cancel', 'cancel'), btn('Checking…', null, { primary: true, disabled: true, busy: true })];
    case 'existing': return [btn('Cancel', 'cancel'), btn('Go Back', null, { disabled: true }), btn('Continue', 'continue', { primary: true })];
    case 'config': return [btn('Cancel', 'cancel'), btn('Go Back', 'back', { disabled: !ACTIONS[s.verdict] }),
      btn({ update: 'Update', 're-install': 'Re-install' }[s.action] ?? 'Install', 'install', { primary: true, disabled: !canInstall(s) })];
    case 'running': return s.stopping ? [btn('Stopping…', null, { primary: true, disabled: true, busy: true })]
      : [btn('Cancel', 'cancel'), btn('Installing…', null, { primary: true, disabled: true, busy: true })];
    case 'failed': case 'stopped': return [btn('Close', 'close'), btn('Start again', 'again', { primary: true })];
    case 'nodevice': return [btn('Skip', 'skip'), btn('Retry', 'retry', { primary: true })];
    default: return [btn('Close', 'close', { primary: true })];
  }
}

export function view(s) {
  const done = STEPS.filter(st => ['done', 'skipped'].includes(s.steps[st.n].state)).length;
  return {
    sidebar: STEPS.map(st => ({ n: st.n, label: stepFor(s, st.n).label, sub: st.sub ?? '', shield: Boolean(st.shield), state: sidebarState(s, st.n) })),
    screen: screen(s),
    buttons: buttons(s),
    footer: { version: `XR Claw ${s.version}`, done, total: TOTAL, percent: Math.round(100 * done / TOTAL) },
    log: { show: !['config', 'blocked', 'existing'].includes(s.phase), open: s.logOpen, lines: s.log },
  };
}

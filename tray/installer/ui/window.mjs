// Install XR Claw's window (#447): glue between the model (installer-model.mjs) and the page. No logic of its own: it performs the
// model's effects through the Rust side (run_script, stop_script, cancel_script, answer_script, list_models, exit_app) and the
// clipboard (copy), feeds the script's lines and the user's input back as events, and draws view(state).
import { init, reduce, view } from './installer-model.mjs';

const { invoke } = window.__TAURI__.core;
const { listen } = window.__TAURI__.event;

const MODELS_DELAY = 600;   // ms after the last keystroke before the endpoint is asked

const SHIELD = '<path d="M8 1 2.5 3.2v4.3c0 3.4 2.3 6 5.5 7.5 3.2-1.5 5.5-4.1 5.5-7.5V3.2L8 1z" fill="#8E5A00"></path>';
const icon = (kind, size = 16) => {
  const svg = (label, body, cls = '') => `<svg ${cls} width="${size}" height="${size}" viewBox="0 0 16 16" role="img" aria-label="${label}">${body}</svg>`;
  switch (kind) {
    case 'done': return svg('done', '<circle cx="8" cy="8" r="8" fill="#1F8A3B"></circle><path d="M4.5 8.2l2.3 2.3 4.7-4.9" fill="none" stroke="#FFFFFF" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"></path>');
    case 'running': return svg('running', '<circle cx="8" cy="8" r="6.5" fill="none" stroke="#C9D8F2" stroke-width="2"></circle><path d="M8 1.5a6.5 6.5 0 0 1 6.5 6.5" fill="none" stroke="#0A64D8" stroke-width="2" stroke-linecap="round"></path>', 'class="spin"');
    case 'current': return svg('waiting for you', '<circle cx="8" cy="8" r="7" fill="none" stroke="#0A64D8" stroke-width="2"></circle><circle cx="8" cy="8" r="3" fill="#0A64D8"></circle>');
    case 'failed': return svg('failed', '<circle cx="8" cy="8" r="8" fill="#B3261E"></circle><path d="M8 4.2v4.6" stroke="#FFFFFF" stroke-width="1.8" stroke-linecap="round"></path><circle cx="8" cy="11.4" r="1.1" fill="#FFFFFF"></circle>');
    case 'skipped': return svg('skipped', '<circle cx="8" cy="8" r="6.5" fill="none" stroke="#AEAEB2" stroke-width="1.5"></circle><path d="M5 8h6" stroke="#8E8E93" stroke-width="1.5" stroke-linecap="round"></path>');
    case 'shield': return svg('needs an administrator', SHIELD);
    default: return svg('to do', '<circle cx="8" cy="8" r="6.5" fill="none" stroke="#AEAEB2" stroke-width="1.5"></circle>');
  }
};
const esc = text => String(text).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);
const $ = id => document.getElementById(id);

let state = init({ version: await invoke('version') });
let modelsTimer;
let drawn = '';   // the kind of screen drawn: a new one is built, the Configuration's fields are kept while the user types
let scheduled = false;

function dispatch(event) {
  const r = reduce(state, event);
  state = r.state;
  schedule();
  for (const e of r.effects) perform(e);
}

function perform(e) {
  if (e.type === 'run') invoke('run_script', { mode: e.mode, answers: e.answers ?? null });
  else if (e.type === 'stop') invoke('stop_script');
  else if (e.type === 'cancel') invoke('cancel_script');
  else if (e.type === 'exit') invoke('exit_app');
  else if (e.type === 'answer') invoke('answer_script', { text: e.text });
  else if (e.type === 'copy') navigator.clipboard.writeText(e.text);
  else if (e.type === 'models') {
    clearTimeout(modelsTimer);
    modelsTimer = setTimeout(async () => {
      const output = await invoke('list_models', { url: e.url, key: e.key });
      dispatch({ type: 'models', url: e.url, key: e.key, output });
    }, MODELS_DELAY);
  }
}

// --- drawing --------------------------------------------------------------------------------------------------------

function schedule() {
  if (scheduled) return;
  scheduled = true;
  requestAnimationFrame(() => { scheduled = false; draw(view(state)); });
}

function draw(v) {
  $('steps').innerHTML = v.sidebar.map(r => `<li class="${r.state}">${icon(r.state)}<span class="lab"><span>${esc(r.label)}</span>${r.sub ? `<span class="sub">${esc(r.sub)}</span>` : ''}</span>${r.shield ? icon('shield', 12) : ''}</li>`).join('');
  $('version').textContent = v.footer.version;
  document.querySelector('#foot .overall').setAttribute('aria-valuenow', v.footer.percent);
  document.querySelector('#foot .overall div').style.width = `${v.footer.percent}%`;
  $('count').textContent = `${v.footer.done} of ${v.footer.total} steps done`;
  $('buttons').innerHTML = v.buttons.map((b, i) => `<button type="button" data-i="${i}" class="${b.primary ? 'primary' : ''}" ${b.disabled ? 'disabled' : ''}>${esc(b.label)}</button>`).join('');
  $('buttons').querySelectorAll('button').forEach(el => {
    const b = v.buttons[Number(el.dataset.i)];
    if (b.action) el.onclick = () => dispatch({ type: b.action });
  });
  drawScreen(v.screen);
  drawLog(v.log);
}

const head = (s, bad = false) => `<div class="head">${s.eyebrow ? `<div class="eyebrow${bad ? ' bad' : ''}">${esc(s.eyebrow)}</div>` : ''}<h1>${esc(s.title)}</h1>${s.text ? `<p>${esc(s.text)}</p>` : ''}</div>`;
const partsList = parts => parts?.length ? `<ul class="parts">${parts.map(p => `<li class="${p.state}">${icon(p.state, 14)}<span>${esc(p.text)}</span></li>`).join('')}</ul>` : '';

function drawScreen(s) {
  const el = $('screen');
  el.classList.toggle('fill', s.kind === 'config');
  if (s.kind === 'config') {
    if (drawn !== 'config') {
      el.innerHTML = `${head(s)}
        <div class="form">
          <label for="ep">LLM endpoint</label><input id="ep" type="url" placeholder="https://your-llm-server/v1" spellcheck="false" autocomplete="off">
          <label for="key">API key</label><input id="key" type="password" autocomplete="off">
          <label for="model">Model</label><select id="model"></select>
        </div>
        <div class="checks">
          <label><input id="login" type="checkbox"><span>Start XR Claw at login, all accounts</span></label>
          <label><input id="headset" type="checkbox"><span>Install XR Claw on Meta Quest headset</span></label>
        </div>
        <div class="note">${icon('shield')}<span>${esc(s.note)}</span></div>`;
      $('ep').value = s.endpoint; $('key').value = s.apiKey;
      $('ep').oninput = e => dispatch({ type: 'endpoint', value: e.target.value });
      $('key').oninput = e => dispatch({ type: 'apiKey', value: e.target.value });
      $('model').onchange = e => dispatch({ type: 'model', value: e.target.value });
      $('login').onchange = e => dispatch({ type: 'login', value: e.target.checked });
      $('headset').onchange = e => dispatch({ type: 'headset', value: e.target.checked });
      $('ep').focus();
    }
    $('key').placeholder = s.apiKeyPlaceholder;
    const select = $('model');
    select.disabled = s.model.disabled;
    const options = s.model.disabled ? [s.model.placeholder] : s.model.options;
    const html = options.map(o => `<option value="${esc(o)}">${esc(o)}</option>`).join('');
    if (select.dataset.html !== html) { select.innerHTML = html; select.dataset.html = html; }
    if (!s.model.disabled) select.value = s.model.value;
    $('login').checked = s.login;
    $('headset').checked = s.headset;
  } else if (s.kind === 'working') {
    el.innerHTML = `${head(s)}${partsList(s.parts)}
      <div class="bar"><div class="row"><span>This step</span><span>${s.progress} %</span></div>
      <div class="track" role="progressbar" aria-label="This step" aria-valuenow="${s.progress}" aria-valuemin="0" aria-valuemax="100"><div style="width:${s.progress}%"></div></div></div>`;
  } else if (s.kind === 'nodevice') {
    if (drawn !== 'nodevice') {
      el.innerHTML = `${head(s)}<div class="looking">${icon('running').replace('role="img" aria-label="running"', 'aria-hidden="true"')}<span>${esc(s.looking)}</span></div>
        <p class="small">${esc(s.note)}</p>`;
    }
  } else if (s.kind === 'existing') {
    el.innerHTML = `${head(s)}<dl class="facts">${s.facts.map(f => `<dt>${esc(f.key)}</dt><dd>${esc(f.value)}</dd>`).join('')}</dl>
      <div class="action"><strong>${esc(s.action.title)}</strong><span>${esc(s.action.text)}</span></div>
      ${s.rename ? `<div class="how"><span>${esc(s.rename.text)}</span><pre>${esc(s.rename.commands)}</pre></div>` : ''}`;
  } else if (s.kind === 'blocked') {
    el.innerHTML = `${head(s, true)}${s.howTitle ? `<div class="how"><strong>${esc(s.howTitle)}</strong><span>${esc(s.how)}</span>
      ${s.cmd ? `<div class="cmd"><pre>${esc(s.cmd.text)}</pre><button type="button" id="copy">${esc(s.cmd.copy)}</button></div>` : ''}</div>` : ''}
      ${s.broken ? `<div class="how broken"><span>${esc(s.broken.text)}</span><pre>${esc(s.broken.cmd)}</pre></div>` : ''}`;
    if (s.cmd) $('copy').onclick = () => dispatch({ type: 'copy' });
  } else if (s.kind === 'failed' || s.kind === 'stopped') {
    el.innerHTML = `${head(s, s.kind === 'failed')}<div class="again"><strong>${esc(s.again.title)}</strong><span>${esc(s.again.text)}</span></div>`;
  } else if (s.kind === 'done') {
    el.innerHTML = `<div class="done-head"><svg width="40" height="40" viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="8" r="8" fill="#1F8A3B"></circle><path d="M4.5 8.2l2.3 2.3 4.7-4.9" fill="none" stroke="#FFFFFF" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"></path></svg>
      <div><h1>${esc(s.title)}</h1><p>${esc(s.text)}</p></div></div>
      <ul class="rows">${s.rows.map(r => `<li><span class="k">${esc(r.key)}</span><span class="v">${esc(r.value)}</span></li>`).join('')}</ul>`;
  } else {
    el.innerHTML = head(s);
  }
  drawn = s.kind;
}

function drawLog(log) {
  const el = $('log');
  if (!log.show) { el.innerHTML = ''; return; }
  const label = log.open ? 'Hide details' : 'Show details';
  let pre = el.querySelector('pre');
  const toggle = el.querySelector('button');
  if (!toggle || toggle.dataset.open !== String(log.open)) {
    el.innerHTML = `<button type="button" aria-expanded="${log.open}" data-open="${log.open}"><svg width="10" height="10" viewBox="0 0 10 10" aria-hidden="true" style="transform:rotate(${log.open ? 90 : 0}deg)"><path d="M3 1.5 7 5 3 8.5" fill="none" stroke="#0A64D8" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"></path></svg>${label}</button>${log.open ? '<pre></pre>' : ''}`;
    el.querySelector('button').onclick = () => dispatch({ type: 'toggleLog' });
    pre = el.querySelector('pre');
  }
  if (!pre) return;
  const text = log.lines.join('\n');
  if (pre.textContent !== text) {
    const atEnd = pre.scrollTop + pre.clientHeight >= pre.scrollHeight - 4;
    pre.textContent = text;
    if (atEnd) pre.scrollTop = pre.scrollHeight;
  }
}

// --- start ----------------------------------------------------------------------------------------------------------

await listen('installer-line', e => dispatch({ type: 'line', text: e.payload }));
await listen('installer-exit', e => dispatch({ type: 'exit', code: e.payload.code }));
// The window's close button or Quit while the script runs: the model stops it first (#448).
await listen('installer-close', () => dispatch({ type: 'close' }));
dispatch({ type: 'open' });

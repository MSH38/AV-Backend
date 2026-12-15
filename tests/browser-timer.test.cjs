const test = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
const script = fs.readFileSync(path.join(__dirname, '../src/AVSystem.Infrastructure/TimerContent/Assets/timer.js'), 'utf8');

// Exercise the shipped script without dependencies or internet. This is a DOM simulation,
// not Chromium/OBS rendering or physical output acceptance.
function browser(presenter, initial) {
  const nodes = Object.fromEntries(['frame', 'digits', 'cue', 'stale'].map(x => [x, { style: {}, hidden: false, textContent: '' }]));
  const body = { dataset: { role: presenter ? 'presenter' : 'audience' }, style: {} };
  let state = initial, now = 0, fail = false, requests = 0;
  const timeouts = new Map(), intervals = []; let id = 0;
  const context = {
    document: { body, getElementById: x => presenter || !['cue', 'stale'].includes(x) ? nodes[x] : null },
    location: { hash: '#token=non-secret-unit-fixture' }, URLSearchParams, AbortController,
    performance: { now: () => now },
    setTimeout: (fn, ms) => { const key = ++id; timeouts.set(key, { fn, ms }); return key; },
    clearTimeout: key => timeouts.delete(key), setInterval: fn => intervals.push(fn),
    fetch: async (url, options) => {
      requests++;
      assert.equal(url, presenter ? '/presenter/state' : '/audience/state');
      assert.equal(options.headers.Authorization, 'Bearer non-secret-unit-fixture');
      if (fail) throw new Error('offline');
      return { ok: true, json: async () => state };
    }
  };
  vm.runInNewContext(script, context);
  return {
    nodes, body,
    async ready() { await new Promise(setImmediate); },
    async poll(next, offline = false) {
      state = next; fail = offline;
      const entry = [...timeouts].find(([, value]) => value.ms === 200);
      assert.ok(entry, 'Exactly one next-poll timeout is scheduled'); timeouts.delete(entry[0]);
      await entry[1].fn(); await new Promise(setImmediate);
    },
    advance(ms) { now += ms; for (const fn of intervals) fn(); },
    requestCount: () => requests,
    pendingPolls: () => [...timeouts.values()].filter(x => x.ms === 200).length
  };
}
function sample(extra = {}) {
  return { session: 'authority-one', version: 1, remainingSeconds: 61, runState: 'Running', visible: true, stale: false,
    appearance: { width: 960, height: 320, fontSize: 160, font: 'Manrope', digits: '#FFFFFF', background: '#181E2A', transparent: true, warning: '#FFA500', critical: '#FA8072' },
    cue: 'Normal', flashDimmed: false, ...extra };
}

test('Audience never flashes/cues and hides the entire solid output on stale state or transport loss', async () => {
  const b = browser(false, sample({ cue: 'Critical', flashDimmed: true, appearance: { ...sample().appearance, transparent: false } }));
  assert.equal(b.nodes.frame.style.visibility, 'hidden');
  await b.ready();
  assert.equal(b.nodes.digits.textContent, '01:01'); assert.equal(b.nodes.digits.style.opacity, undefined);
  assert.equal(b.nodes.cue.textContent, ''); assert.equal(b.body.style.background, '#181E2A');
  await b.poll(sample({ stale: true }));
  assert.equal(b.nodes.frame.style.visibility, 'hidden'); assert.equal(b.body.style.background, 'transparent');
  await b.poll(sample({ version: 2 })); assert.equal(b.nodes.frame.style.visibility, 'visible');
  await b.poll(null, true); assert.equal(b.nodes.frame.style.visibility, 'hidden');
});

test('Presenter projects flash phase, pause, expiry and reset rather than counting independently', async () => {
  const b = browser(true, sample({ cue: 'Critical', flashDimmed: true })); await b.ready();
  assert.equal(b.nodes.digits.style.opacity, '0.35'); assert.equal(b.nodes.cue.textContent, 'CRITICAL');
  b.advance(1000); assert.equal(b.nodes.digits.textContent, '01:01'); // No local decrement.
  await b.poll(sample({ version: 2, runState: 'Paused', flashDimmed: false }));
  assert.equal(b.nodes.digits.style.opacity, '1');
  await b.poll(sample({ version: 3, runState: 'Expired', remainingSeconds: 0, cue: 'Expired' }));
  assert.equal(b.nodes.digits.textContent, '00:00'); assert.equal(b.nodes.cue.textContent, 'TIME IS UP');
  await b.poll(sample({ version: 4, runState: 'Ready', remainingSeconds: 600 }));
  assert.equal(b.nodes.digits.textContent, '10:00'); assert.equal(b.nodes.cue.textContent, '');
  b.advance(2000); assert.equal(b.nodes.stale.hidden, false); assert.equal(b.nodes.digits.style.opacity, '1');
});

test('Old snapshots cannot overwrite newer samples; new authority sessions reconcile; polling stays bounded', async () => {
  const b = browser(false, sample({ version: 10 })); await b.ready();
  await b.poll(sample({ version: 9, remainingSeconds: 999 })); assert.equal(b.nodes.digits.textContent, '01:01');
  await b.poll(sample({ session: 'authority-two', version: 1, remainingSeconds: 30 }));
  assert.equal(b.nodes.digits.textContent, '00:30');
  for (let i = 0; i < 20; i++) await b.poll(sample({ session: 'authority-two', version: i + 2, remainingSeconds: 30 }));
  assert.equal(b.pendingPolls(), 1); assert.equal(b.requestCount(), 23);
});

test('Explicit timer visibility hides both digits and background without affecting the authority', async () => {
  const b = browser(false, sample({ visible: false, appearance: { ...sample().appearance, transparent: false } })); await b.ready();
  assert.equal(b.nodes.frame.style.visibility, 'hidden'); assert.equal(b.body.style.background, 'transparent');
});

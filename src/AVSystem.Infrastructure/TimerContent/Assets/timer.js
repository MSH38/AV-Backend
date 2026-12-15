'use strict';
(() => {
  const presenter = document.body.dataset.role === 'presenter';
  const frame = document.getElementById('frame');
  const digits = document.getElementById('digits');
  const cue = document.getElementById('cue');
  const stale = document.getElementById('stale');
  const token = new URLSearchParams(location.hash.slice(1)).get('token') || '';
  let session = null, version = -1, lastSuccess = -Infinity;
  function unavailable() {
    if (presenter) {
      stale.hidden = false;
      frame.style.opacity = '1';
      digits.style.opacity = '1';
      cue.textContent = '';
    } else { frame.style.visibility = 'hidden'; document.body.style.background = 'transparent'; }
  }
  function render(state) {
    if (state.session !== session) { session = state.session; version = -1; }
    if (state.version < version) return;
    version = state.version;
    if (state.stale) { unavailable(); return; }
    lastSuccess = performance.now();
    const a = state.appearance;
    document.body.style.background = !state.visible || a.transparent ? 'transparent' : a.background;
    frame.style.width = `min(100vw, ${a.width}px)`;
    frame.style.height = `min(100vh, ${a.height}px)`;
    frame.style.fontFamily = a.font === 'Manrope' ? 'TimerManrope, sans-serif' : a.font;
    digits.style.fontSize = `min(${a.fontSize}px, 18vw, 60vh)`;
    frame.style.visibility = state.visible ? 'visible' : 'hidden';
    // Format authoritative samples only: no countdown, interpolation or timer commands here.
    const seconds = Math.max(0, state.remainingSeconds);
    digits.textContent = `${Math.floor(seconds / 60).toString().padStart(2, '0')}:${(seconds % 60).toString().padStart(2, '0')}`;
    digits.style.color = a.digits;
    if (presenter) {
      stale.hidden = true;
      digits.style.color = state.cue === 'Warning' ? a.warning : ['Critical', 'Expired'].includes(state.cue) ? a.critical : a.digits;
      digits.style.opacity = state.flashDimmed ? '0.35' : '1';
      cue.textContent = state.cue === 'Expired' ? 'TIME IS UP' : ['Warning', 'Critical'].includes(state.cue) ? state.cue.toUpperCase() : '';
      cue.style.color = digits.style.color;
    }
  }
  async function poll() {
    const abort = new AbortController();
    const timeout = setTimeout(() => abort.abort(), 1500);
    try {
      const response = await fetch(`/${presenter ? 'presenter' : 'audience'}/state`, {
        headers: { Authorization: `Bearer ${token}` }, signal: abort.signal, cache: 'no-store', redirect: 'error'
      });
      if (!response.ok) throw new Error('Unavailable');
      render(await response.json());
    } catch { unavailable(); }
    finally { clearTimeout(timeout); setTimeout(poll, 200); } // One in-flight fetch; no accumulating intervals.
  }
  unavailable();
  setInterval(() => { if (performance.now() - lastSuccess >= 2000) unavailable(); }, 100);
  poll();
})();

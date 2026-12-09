(function () {
  const cueBall = document.getElementById('cueBall');
  const contactDot = document.getElementById('contactDot');
  const clearButton = document.getElementById('clearButton');

  // The scoreboard's wait, and its reason: long enough to ride out the reconnects EventSource attempts by itself, short
  // enough that nobody reads a frozen cue ball as a live one. Deliberately not a watchdog on frames — the host sends one
  // per change rather than a heartbeat, so a quiet table and a dead host look identical from here, and only an error
  // starts this clock.
  const STALE_AFTER_MS = 4000;

  // Whether the operator asked for the cue at all, which the payload only says once a frame has arrived. Off by
  // default because a mark on the overlay is their call, not ours.
  let staleCueEnabled = false;
  let staleTimer = null;

  function setStaleCue(stale) {
    document.body.classList.toggle('stale', stale);
  }

  function scheduleStaleCue(source) {
    clearTimeout(staleTimer);
    staleTimer = setTimeout(() => {
      if (staleCueEnabled && source.readyState !== EventSource.OPEN)
        setStaleCue(true);
    }, STALE_AFTER_MS);
  }

  function clearStaleCue() {
    clearTimeout(staleTimer);
    setStaleCue(false);
  }

  function render(state) {
    // A frame is proof the stream is alive, so it clears the cue and carries whether the cue is on at all.
    staleCueEnabled = state.staleCueEnabled === true;
    clearStaleCue();

    if (state.x == null || state.y == null) {
      contactDot.classList.remove('visible');
      return;
    }

    contactDot.style.left = (state.x * 100) + '%';
    contactDot.style.top = (state.y * 100) + '%';
    contactDot.classList.add('visible');
  }

  function postJson(url, body) {
    fetch(url, {
      method: 'POST',
      headers: body ? { 'Content-Type': 'application/json' } : undefined,
      body: body ? JSON.stringify(body) : undefined
    }).catch((err) => console.error('Cue ball request failed', err));
  }

  cueBall.addEventListener('click', (event) => {
    const rect = cueBall.getBoundingClientRect();
    const radius = rect.width / 2;
    const dx = event.clientX - (rect.left + radius);
    const dy = event.clientY - (rect.top + radius);
    const distance = Math.sqrt(dx * dx + dy * dy);

    // Clamp the click to inside the ball's circle so the dot never lands off the sphere.
    const scale = distance > radius ? radius / distance : 1;
    const x = (radius + dx * scale) / rect.width;
    const y = (radius + dy * scale) / rect.height;

    postJson('/overlay/api/cueball/contact', { x, y });
  });

  clearButton.addEventListener('click', () => postJson('/overlay/api/cueball/clear'));

  function connect() {
    const source = new EventSource('/overlay/api/cueball/stream');
    source.onmessage = (event) => {
      try {
        render(JSON.parse(event.data));
      } catch (err) {
        console.error('Failed to parse cue ball state', err);
      }
    };
    source.onopen = clearStaleCue;
    source.onerror = () => scheduleStaleCue(source);
  }

  connect();
})();

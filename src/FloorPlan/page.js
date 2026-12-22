// Floor Plan's web half. Runs in Root.html, the document every game page iframe sits in. While the game's Layout screen
// is up it puts the spot editor panel on the right of that screen, built like Layout's own buttons. Every word comes
// from the plugin in the view it sends, so this script holds no text of its own. Talks to the plugin through Exiled's
// Toolkit's page API ("slmod|floorplan|<verb>") and is driven by window.__slfloorplan.show(view).
(function () {
  if (window.__slfloorplan) return;

  var PREFIX = 'slmod|floorplan|';
  var PANEL_ID = 'fp-panel';
  var STYLE_ID = 'fp-style';
  var LAYOUT_PAGE = /BuildTips\.html/;

  var etk = null;
  var layoutWatch = null;
  var view = null;
  var version = 0;
  var placed = null;
  var hasReportedPlaced = false;
  var fineOpen = false;
  var addOpen = false;
  var presetsOpen = false;
  var presetText = '';

  function send(message) {
    if (etk) etk.send(PREFIX, message);
  }

  // Layout's own look (its cancel button: dark plate, amber text and border, amber corner marks), so the panel reads as
  // part of that screen. It sits on the right, clear of Defense Manager's bar at the top middle.
  var CSS = [
    '#fp-panel{position:fixed;top:90px;right:24px;z-index:50;width:300px;max-height:calc(100% - 180px);overflow-y:auto;display:flex;flex-direction:column;gap:8px;padding:12px;background-color:rgba(12,12,14,.85);border:1px solid rgba(235,163,8,.4);color:#EBA308;font-size:13px;font-weight:700;letter-spacing:1px}',
    '#fp-panel .fp-head{display:flex;align-items:center;justify-content:space-between;gap:8px}',
    '#fp-panel .fp-title{font-size:16px;letter-spacing:2px}',
    '#fp-panel .fp-sub{color:rgba(235,163,8,.75);font-weight:400}',
    '#fp-panel .fp-note{padding:6px 8px;border:1px solid rgba(235,163,8,.3);background-color:rgba(235,163,8,.08);font-weight:400}',
    '#fp-panel .fp-sect{margin-top:4px;color:rgba(235,163,8,.7);font-size:12px;letter-spacing:2px}',
    '#fp-panel .fp-row{display:flex;flex-wrap:wrap;gap:6px}',
    '#fp-panel .fp-grid{display:grid;grid-template-columns:repeat(3,1fr);gap:6px}',
    '#fp-panel .fp-line{font-weight:400;color:#f3d38a}',
    '#fp-panel .fp-small{font-size:11px;font-weight:400;color:rgba(235,163,8,.65);overflow-wrap:anywhere}',
    '#fp-panel .fp-hint{font-size:11px;font-weight:400;color:rgba(235,163,8,.65)}',
    '#fp-panel .fp-rule{border-top:1px solid rgba(235,163,8,.25);margin:2px 0}',
    '#fp-panel .fp-lock{border-color:rgba(158,158,158,.5);background-color:rgba(158,158,158,.1);color:#e0e0e0}',
    '#fp-panel .fp-warn{border-color:rgba(229,57,53,.6);background-color:rgba(229,57,53,.12);color:#ff8a80}',
    '#fp-panel .fp-btn{position:relative;font-family:inherit;background-color:rgba(12,12,14,.8);border:1px solid rgba(235,163,8,.4);color:#EBA308;font-size:13px;font-weight:700;padding:6px 10px;cursor:pointer;letter-spacing:1px;white-space:nowrap;transition:background-color .15s,border-color .15s}',
    '#fp-panel .fp-btn:hover:not(:disabled){background-color:rgba(235,163,8,.15);border-color:rgba(235,163,8,.7)}',
    '#fp-panel .fp-btn:active:not(:disabled){background-color:rgba(235,163,8,.25)}',
    '#fp-panel .fp-btn.fp-on{background-color:rgba(235,163,8,.3);border-color:#EBA308;color:#fff3cf}',
    '#fp-panel .fp-btn.fp-danger:hover:not(:disabled){background-color:rgba(229,57,53,.18);border-color:rgba(229,57,53,.75);color:#ff8a80}',
    '#fp-panel .fp-btn:disabled{opacity:.4;cursor:default}',
    '#fp-panel .fp-input{flex:1;min-width:0;font-family:inherit;font-size:13px;padding:6px 8px;background-color:rgba(12,12,14,.8);border:1px solid rgba(235,163,8,.4);color:#f3d38a;outline:none}',
    '#fp-panel .fp-input:focus{border-color:#EBA308}'
  ].join('\n');

  function show(data) {
    view = data || null;
    version++;

    // A preset just saved under the typed name comes back picked, so the box is cleared for the next one.
    if (view && view.presets && view.presets.picked && presetText.trim().toLowerCase() === view.presets.picked.toLowerCase()) presetText = '';

    if (layoutWatch) layoutWatch.refresh();
  }

  // A node in an iframe the game dropped, or in a document the iframe has since replaced, still reads as connected to
  // its own document, so the iframe and its document are checked too.
  function isPlaced() {
    return !!placed && !!view && placed.frame.isConnected && placed.frame.contentDocument === placed.doc && placed.node.isConnected && placed.node.getAttribute('data-version') === String(version);
  }

  // The Layout screen is a same-origin iframe the game creates and drops whenever it likes, so the Toolkit hands it
  // over at every check; the panel is put back when it went missing or its view changed.
  function onLayoutPage(doc, frame) {
    if (!view && !placed) return;
    if (view && isPlaced()) return;

    placed = null;
    placePanel(frame, doc);
  }

  // The panel is drawn again only when its view changed, so the game's hover and click state on it is not reset every
  // poll. It goes away whenever Layout closes or the game is left.
  function placePanel(frame, doc) {
    var existing = doc.getElementById(PANEL_ID);

    if (!view || !doc.body) {
      if (existing) existing.remove();

      return;
    }

    if (existing && existing.getAttribute('data-version') === String(version)) {
      placed = { frame: frame, doc: doc, node: existing };

      return;
    }

    etk.addStyle(doc, STYLE_ID, CSS);

    var panel = drawPanel(doc);
    var wasTyping = !!existing && !!doc.activeElement && existing.contains(doc.activeElement) && doc.activeElement.className === 'fp-input';

    var scrolled = existing ? existing.scrollTop : 0;

    if (existing) existing.parentNode.replaceChild(panel, existing);
    else doc.body.appendChild(panel);

    // The new panel starts at the top, so it goes back to where the player had scrolled the old one.
    if (existing) panel.scrollTop = scrolled;

    // A redraw while the player types into the preset name box keeps the keyboard in the box.
    if (wasTyping) keepTyping(panel);

    placed = { frame: frame, doc: doc, node: panel };

    if (!hasReportedPlaced) send('diag|editor panel placed on the Layout screen');
    hasReportedPlaced = true;
  }

  // The whole panel is marked unity-interactive, as Layout marks its own buttons, so the page tells the game where it is
  // and a click on it, grayed buttons included, never falls through to the world behind.
  function drawPanel(doc) {
    var w = view.words || {};
    var panel = doc.createElement('div');

    function el(tag, className, text) {
      var node = doc.createElement(tag);

      if (className) node.className = className;
      if (text != null) node.textContent = text;

      return node;
    }

    function button(text, action, isEnabled, extraClass) {
      var node = el('button', 'fp-btn' + (extraClass ? ' ' + extraClass : ''), text);
      var corners = ['tl', 'tr', 'bl', 'br'];

      node.setAttribute('data-act', action);

      if (!isEnabled) node.disabled = true;

      corners.forEach(function (corner) { node.appendChild(el('div', 'corner ' + corner)); });

      return node;
    }

    function row(className) {
      var node = el('div', className || 'fp-row');

      for (var i = 1; i < arguments.length; i++) {
        if (arguments[i]) node.appendChild(arguments[i]);
      }

      return node;
    }

    panel.id = PANEL_ID;
    panel.className = 'unity-interactive';
    panel.setAttribute('data-version', String(version));
    panel.appendChild(row('fp-head', el('div', 'fp-title', w.title), view.home ? button(view.open ? w.closeEditor : w.openEditor, 'toggle', true, view.open ? 'fp-on' : '') : null));

    if (view.home) panel.appendChild(el('div', 'fp-sub', view.home));
    if (view.unknown) panel.appendChild(el('div', 'fp-note', view.unknown));
    if (view.open) drawEditor(panel, w, el, button, row);

    panel.addEventListener('click', onClick);
    panel.addEventListener('mousedown', function (e) { e.stopPropagation(); });

    return panel;
  }

  // Only what applies shows: with nothing selected, adding and checking; with a spot selected, its card with the few
  // things most changes need, and every finer tool folded under Fine tune until it is opened. Which folds are open is
  // the page's own, kept across redraws.
  function drawEditor(panel, w, el, button, row) {
    var sel = view.sel;

    if (view.note) panel.appendChild(el('div', 'fp-note', view.note));
    if (view.placing || view.aligning) panel.appendChild(row('fp-row', button(w.cancel, 'cancel', true, 'fp-on')));

    if (sel) drawSelected(panel, sel, w, el, button, row);

    panel.appendChild(el('div', 'fp-rule'));
    panel.appendChild(row('fp-row',
      button((addOpen ? '- ' : '+ ') + w.add, 'local|add', true, addOpen ? 'fp-on' : ''),
      button(w.check, 'check', true, ''),
      view.canNext ? button(w.next, 'next', true, '') : null,
      button(w.undo, 'undo', !!view.canUndo, '')));

    if (addOpen || isPlacingNew()) {
      var adds = row();

      (view.types || []).forEach(function (type) { adds.appendChild(button(type.label, 'add|' + type.t, true, type.on ? 'fp-on' : '')); });
      panel.appendChild(adds);
    }

    if (view.problem) panel.appendChild(el('div', 'fp-note fp-warn', view.problem));
    if (view.gapHint) panel.appendChild(el('div', 'fp-note fp-warn', view.gapHint));
    panel.appendChild(row('fp-row', button(view.snapLabel, 'snap', true, view.snap ? 'fp-on' : '')));
    panel.appendChild(row('fp-row', button((presetsOpen ? '- ' : '+ ') + w.presets, 'local|presets', true, presetsOpen ? 'fp-on' : '')));
    if (presetsOpen) drawPresets(panel, view.presets || {}, w, el, button, row);
    if (view.summary) panel.appendChild(el('div', 'fp-small', view.summary));
    if (view.notLive) panel.appendChild(el('div', 'fp-small', view.notLive));
  }

  // The plugin keeps the picked preset, so Load and Update know which one. The typed name stays in the page until Save as new.
  function drawPresets(panel, presets, w, el, button, row) {
    var names = presets.names || [];
    var picks = row();
    var box = el('input', 'fp-input');

    names.forEach(function (name) { picks.appendChild(button(name, 'presetpick|' + encodeURIComponent(name), true, name === presets.picked ? 'fp-on' : '')); });
    if (names.length) panel.appendChild(picks);
    if (presets.none) panel.appendChild(el('div', 'fp-hint', presets.none));
    panel.appendChild(row('fp-row', button(w.loadPreset, 'presetload', !!presets.picked, ''), button(w.updatePreset, 'presetupdate', !!presets.picked, '')));
    box.setAttribute('type', 'text');
    box.setAttribute('maxlength', '40');
    box.setAttribute('placeholder', w.presetName);
    box.value = presetText;
    box.addEventListener('input', function () { presetText = box.value; });
    box.addEventListener('keydown', function (e) { if (e.key === 'Enter') send('presetnew|' + encodeURIComponent(presetText)); });
    panel.appendChild(row('fp-row', box, button(w.newPreset, 'presetnew', true, '')));
    if (presets.hint) panel.appendChild(el('div', 'fp-small', presets.hint));
  }

  function keepTyping(panel) {
    var box = panel.querySelector('.fp-input');

    if (box && box.focus) box.focus();
  }

  function drawSelected(panel, sel, w, el, button, row) {
    panel.appendChild(row('fp-head', el('div', 'fp-sect', w.selection), button('x', 'deselect', true, '')));
    panel.appendChild(el('div', 'fp-line', sel.type + ' - ' + sel.state + ' - ' + sel.where));

    if (sel.lock) {
      panel.appendChild(el('div', 'fp-note fp-lock', sel.lock.line));
      if (sel.lock.buy) panel.appendChild(row('fp-row', button(sel.lock.buy, 'buy', !!sel.lock.canBuy, 'fp-on')));
    }

    var main = row('fp-row', button(sel.moving ? w.cancel : w.moveTo, sel.moving ? 'cancel' : 'move', true, sel.moving ? 'fp-on' : ''));

    (sel.sizes || []).forEach(function (size) { main.appendChild(button(size.label, 'size|' + size.t, true, size.on ? 'fp-on' : '')); });
    main.appendChild(button(sel.del, 'delete', !!sel.canDel, 'fp-danger'));
    panel.appendChild(main);
    panel.appendChild(row('fp-row', button((fineOpen ? '- ' : '+ ') + w.fineTune, 'local|fine', true, fineOpen ? 'fp-on' : '')));

    // Line up with sits in Fine tune; while it waits for a click its button stays in view.
    if (fineOpen || view.aligning) drawFineTune(panel, sel, w, el, button, row);
  }

  function drawFineTune(panel, sel, w, el, button, row) {
    var steps = row();

    panel.appendChild(el('div', 'fp-small', sel.name));
    panel.appendChild(el('div', 'fp-small', sel.pos + '  ' + sel.turn));
    (view.steps || []).forEach(function (step, i) { steps.appendChild(button(step.label, 'step|' + i, true, step.on ? 'fp-on' : '')); });
    panel.appendChild(el('div', 'fp-sect', w.step));
    panel.appendChild(steps);
    if (view.stepHint) panel.appendChild(el('div', 'fp-hint', view.stepHint));
    panel.appendChild(row('fp-grid',
      button(w.up, 'nudge|up', true, ''), button(w.forward, 'nudge|forward', true, ''), button(w.down, 'nudge|down', true, ''),
      button(w.left, 'nudge|left', true, ''), button(w.back, 'nudge|back', true, ''), button(w.right, 'nudge|right', true, '')));
    panel.appendChild(row('fp-row', button(w.turnLeft, 'turn|-1', true, ''), button(w.turnRight, 'turn|1', true, '')));
    panel.appendChild(el('div', 'fp-sect', w.slide));
    panel.appendChild(row('fp-row',
      button(w.left, 'slide|left', true, ''), button(w.forward, 'slide|forward', true, ''),
      button(w.back, 'slide|back', true, ''), button(w.right, 'slide|right', true, '')));
    panel.appendChild(el('div', 'fp-sect', w.beside));
    panel.appendChild(row('fp-row', button(w.left, 'beside|left', true, ''), button(w.right, 'beside|right', true, ''), button(w.inFront, 'beside|front', true, '')));
    panel.appendChild(row('fp-row', button(w.lineUp, 'align', true, view.aligning ? 'fp-on' : '')));
  }

  function isPlacingNew() {
    return (view.types || []).some(function (type) { return type.on; });
  }

  function onClick(e) {
    var node = e.target;

    e.stopPropagation();

    while (node && node.getAttribute && !node.getAttribute('data-act')) node = node.parentNode;

    if (!node || !node.getAttribute || node.disabled) return;

    var act = node.getAttribute('data-act');

    if (act.indexOf('local|') === 0) {
      toggleFold(act.substring(6));

      return;
    }

    if (act === 'presetnew') act += '|' + encodeURIComponent(presetText);

    send(act);
  }

  // Folding a part of the panel open or shut changes nothing in the game, so the page redraws itself.
  function toggleFold(which) {
    if (which === 'fine') fineOpen = !fineOpen;
    if (which === 'add') addOpen = !addOpen;
    if (which === 'presets') presetsOpen = !presetsOpen;

    show(view);
  }

  window.__slfloorplan = { show: show };

  // The game can run this script before the Toolkit's: the panel waits for it, and a view sent meanwhile is kept.
  (window.ExiledToolkitReady = window.ExiledToolkitReady || []).push(function (toolkit) {
    etk = toolkit;
    layoutWatch = etk.watchPages(LAYOUT_PAGE, onLayoutPage, { everyCheck: true });
    send('ready');
  });
})();

// Floor Plan's web half. Runs in Root.html, the document every game page iframe sits in. While the game's Layout screen
// is up it puts the spot editor panel on the right of that screen. Every word comes from the plugin in the view it
// sends, so this script holds no text of its own. Talks to the plugin through Exiled's Toolkit's page API
// ("slmod|floorplan|<verb>") and is driven by window.__slfloorplan.show(view).
(function () {
  if (window.__slfloorplan) return;

  var PREFIX = 'slmod|floorplan|';
  var PANEL_ID = 'fp-panel';
  var STYLE_ID = 'fp-style';
  var SVG = 'http://www.w3.org/2000/svg';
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
  var isAskingReset = false;
  var presetText = '';
  var isTyping = false;

  function send(message) {
    if (etk) etk.send(PREFIX, message);
  }

  // The game sends no keys to its pages while playing, so the plugin turns them on while the preset name box is in use.
  function typing(isOn) {
    if (isTyping === isOn) return;

    isTyping = isOn;
    send('focus|' + (isOn ? '1' : '0'));
  }

  // The plugin calls this when the player clicks the floor, which the page itself never hears about.
  function stopTyping() {
    var box = placed && placed.node.querySelector('.fp-input');

    if (box) box.blur();

    typing(false);
  }

  // Icons from Material Design Icons.
  var ICONS = {
    away: 'M13,20H11V8L5.5,13.5L4.08,12.08L12,4.16L19.92,12.08L18.5,13.5L13,8V20Z',
    near: 'M11,4H13V16L18.5,10.5L19.92,11.92L12,19.84L4.08,11.92L5.5,10.5L11,16V4Z',
    left: 'M20,11V13H8L13.5,18.5L12.08,19.92L4.16,12L12.08,4.08L13.5,5.5L8,11H20Z',
    right: 'M4,11V13H16L10.5,18.5L11.92,19.92L19.84,12L11.92,4.08L10.5,5.5L16,11H4Z',
    up: 'M4.08,11.92L12,4L19.92,11.92L18.5,13.33L13,7.83V22H11V7.83L5.5,13.33L4.08,11.92M12,4H22V2H2V4H12Z',
    down: 'M19.92,12.08L12,20L4.08,12.08L5.5,10.67L11,16.17V2H13V16.17L18.5,10.66L19.92,12.08M12,20H2V22H22V20H12Z',
    turnLeft: 'M13,4.07V1L8.45,5.55L13,10V6.09C15.84,6.57 18,9.03 18,12C18,14.97 15.84,17.43 13,17.91V19.93C16.95,19.44 20,16.08 20,12C20,7.92 16.95,4.56 13,4.07M7.1,18.32C8.26,19.22 9.61,19.76 11,19.93V17.9C10.13,17.75 9.29,17.41 8.54,16.87L7.1,18.32M6.09,13H4.07C4.24,14.39 4.79,15.73 5.69,16.89L7.1,15.47C6.58,14.72 6.23,13.88 6.09,13M7.11,8.53L5.7,7.11C4.8,8.27 4.24,9.61 4.07,11H6.09C6.23,10.13 6.58,9.28 7.11,8.53Z',
    turnRight: 'M16.89,15.5L18.31,16.89C19.21,15.73 19.76,14.39 19.93,13H17.91C17.77,13.87 17.43,14.72 16.89,15.5M13,17.9V19.92C14.39,19.75 15.74,19.21 16.9,18.31L15.46,16.87C14.71,17.41 13.87,17.76 13,17.9M19.93,11C19.76,9.61 19.21,8.27 18.31,7.11L16.89,8.53C17.43,9.28 17.77,10.13 17.91,11M15.55,5.55L11,1V4.07C7.06,4.56 4,7.92 4,12C4,16.08 7.05,19.44 11,19.93V17.91C8.16,17.43 6,14.97 6,12C6,9.03 8.16,6.57 11,6.09V10L15.55,5.55Z',
    move: 'M13,6V11H18V7.75L22.25,12L18,16.25V13H13V18H16.25L12,22.25L7.75,18H11V13H6V16.25L1.75,12L6,7.75V11H11V6H7.75L12,1.75L16.25,6H13Z',
    undo: 'M12.5,8C9.85,8 7.45,9 5.6,10.6L2,7V16H11L7.38,12.38C8.77,11.22 10.54,10.5 12.5,10.5C16.04,10.5 19.05,12.81 20.1,16L22.47,15.22C21.08,11.03 17.15,8 12.5,8Z',
    close: 'M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z',
    fold: 'M7.41,8.58L12,13.17L16.59,8.58L18,10L12,16L6,10L7.41,8.58Z',
    plus: 'M19,13H13V19H11V13H5V11H11V5H13V11H19V13Z',
    check: 'M21,7L9,19L3.5,13.5L4.91,12.09L9,16.17L19.59,5.59L21,7Z',
    plan: 'M10,5V10H9V5H5V13H9V12H10V17H9V14H5V19H12V17H13V19H19V17H21V21H3V3H21V15H19V10H13V15H12V9H19V5H10Z'
  };

  // The mods' shared flat look, on the right of the screen, clear of Defense Manager's bar at the top middle. The top bar and the buttons at the bottom stay in view while the rest scrolls.
  var CSS = [
    '#fp-panel{position:fixed;top:90px;right:24px;z-index:50;width:300px;max-height:calc(100% - 180px);overflow-y:auto;box-sizing:border-box;background:#17130f;border:1px solid #ffffff1c;border-radius:12px;color:#ece6da;font:13px/1.35 "Noto Sans SC","Microsoft YaHei","PingFang SC",sans-serif;user-select:none}',
    '#fp-panel *{box-sizing:border-box}',
    '#fp-panel::-webkit-scrollbar{width:8px}',
    '#fp-panel::-webkit-scrollbar-thumb{background:#5a4d3e;border-radius:4px}',
    '#fp-panel svg{width:16px;height:16px;fill:currentColor;flex:none;pointer-events:none}',
    '#fp-panel .fp-top{position:sticky;top:0;z-index:1;display:flex;align-items:center;gap:10px;padding:10px 12px;background:#211b16;border-bottom:1px solid #ffffff1c}',
    '#fp-panel .fp-logo{display:flex;align-items:center;justify-content:center;width:32px;height:32px;flex:none;border-radius:8px;background:#0f0c0a;color:#ffc933}',
    '#fp-panel .fp-logo svg{width:20px;height:20px}',
    '#fp-panel .fp-names{flex:1;min-width:0}',
    '#fp-panel .fp-title{font-size:16px;font-weight:700;line-height:1.2;color:#f4efe6}',
    '#fp-panel .fp-sub{font-size:12px;color:#a9a196;overflow-wrap:anywhere}',
    '#fp-panel .fp-body{display:flex;flex-direction:column;gap:8px;padding:12px}',
    '#fp-panel .fp-foot{position:sticky;bottom:0;display:flex;flex-wrap:wrap;gap:6px;padding:10px 12px;background:#211b16;border-top:1px solid #ffffff1c}',
    '#fp-panel .fp-foot .fp-btn{flex:1 1 auto}',
    '#fp-panel .fp-note{padding:8px 10px;border-radius:8px;background:#2c251e;color:#d9cfc0;overflow-wrap:anywhere}',
    '#fp-panel .fp-card{display:flex;flex-direction:column;gap:8px;padding:10px;border:1px solid #ffffff1c;border-radius:10px;background:#1b1612}',
    '#fp-panel .fp-head{display:flex;align-items:flex-start;gap:8px}',
    '#fp-panel .fp-name{font-size:15px;font-weight:700;color:#f4efe6;overflow-wrap:anywhere}',
    '#fp-panel .fp-sect{font-size:12px;font-weight:700;color:#c9a46a}',
    '#fp-panel .fp-small{font-size:12px;color:#a9a196;overflow-wrap:anywhere}',
    '#fp-panel .fp-row{display:flex;flex-wrap:wrap;gap:6px}',
    '#fp-panel .fp-row>.fp-btn{flex:1 1 auto}',
    '#fp-panel .fp-grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:6px}',
    '#fp-panel .fp-pair{display:flex;flex-wrap:wrap;gap:6px}',
    '#fp-panel .fp-pair>.fp-btn{flex:1 1 45%}',
    '#fp-panel .fp-grid .fp-btn{flex-direction:column;gap:2px;padding:6px 2px;font-size:12px}',
    '#fp-panel .fp-btn{display:flex;align-items:center;justify-content:center;gap:6px;min-height:32px;margin:0;padding:5px 10px;border:1px solid transparent;border-radius:8px;background:#40372d;color:#ece6da;font:inherit;font-weight:600;line-height:1.25;cursor:pointer;max-width:100%;overflow-wrap:break-word}',
    '#fp-panel .fp-btn span{min-width:0}',
    '#fp-panel .fp-btn:hover:not(:disabled){background:#5a4d3e}',
    '#fp-panel .fp-btn.fp-on{border-color:#ffc933;background:#51442f;color:#ffc933}',
    '#fp-panel .fp-btn.fp-go{background:#ffc933;color:#17130f}',
    '#fp-panel .fp-btn.fp-go:hover:not(:disabled){background:#ffd65f}',
    '#fp-panel .fp-btn.fp-danger{color:#ff8a78}',
    '#fp-panel .fp-btn.fp-danger.fp-on{border-color:#ff6b57;background:#ff6b5726}',
    '#fp-panel .fp-btn.fp-icon{flex:none;width:28px;min-height:28px;padding:0;background:transparent;color:#a9a196}',
    '#fp-panel .fp-btn.fp-icon:hover:not(:disabled){background:#40372d;color:#f4efe6}',
    '#fp-panel .fp-btn.fp-fold{justify-content:flex-start;padding:4px 0;background:transparent;color:#c9a46a}',
    '#fp-panel .fp-btn.fp-fold:hover:not(:disabled){background:transparent;color:#ffc933}',
    '#fp-panel .fp-btn.fp-fold svg{transform:rotate(-90deg)}',
    '#fp-panel .fp-btn.fp-fold.fp-open svg{transform:none}',
    '#fp-panel .fp-btn:disabled{opacity:.4;cursor:default}',
    '#fp-panel .fp-pill{padding:1px 8px;border-radius:9px;background:#40372d;color:#d9cfc0;font-size:12px}',
    '#fp-panel .fp-lock{background:#2c251e;color:#ffb02e}',
    '#fp-panel .fp-warn{background:#ff6b5726;color:#ff8a78}',
    '#fp-panel .fp-input{flex:1 1 130px;min-width:0;height:32px;padding:0 10px;border:1px solid #ffffff1c;border-radius:8px;background:#0e0b09;color:#ece6da;font:inherit;outline:none}',
    '#fp-panel .fp-input:focus{border-color:#ffc933}'
  ].join('\n');

  function show(data) {
    view = data || null;
    if (!view) typing(false);
    if (!view || !view.open || !view.canResetAll) isAskingReset = false;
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
    if (!wasTyping || !keepTyping(panel)) typing(false);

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

    function icon(name) {
      var svg = doc.createElementNS(SVG, 'svg');
      var path = doc.createElementNS(SVG, 'path');

      svg.setAttribute('viewBox', '0 0 24 24');
      path.setAttribute('d', ICONS[name]);
      svg.appendChild(path);

      return svg;
    }

    // A button without a word on it is read out by its label.
    function button(text, action, isEnabled, extraClass, iconName) {
      var isIconOnly = extraClass === 'fp-icon';
      var node = el('button', 'fp-btn' + (extraClass ? ' ' + extraClass : ''));

      node.setAttribute('data-act', action);

      if (iconName) node.appendChild(icon(iconName));
      if (isIconOnly) node.setAttribute('aria-label', text);
      else node.appendChild(el('span', '', text));
      if (!isEnabled) node.disabled = true;

      return node;
    }

    function row(className) {
      var node = el('div', className);

      for (var i = 1; i < arguments.length; i++) {
        if (arguments[i]) node.appendChild(arguments[i]);
      }

      return node;
    }

    panel.id = PANEL_ID;
    panel.className = 'unity-interactive';
    panel.setAttribute('data-version', String(version));
    panel.appendChild(row('fp-top',
      row('fp-logo', icon('plan')),
      row('fp-names', el('div', 'fp-title', w.title), view.home ? el('div', 'fp-sub', view.home) : null),
      view.home ? button(view.open ? w.closeEditor : w.openEditor, 'toggle', true, 'fp-go') : null));

    if (view.unknown) panel.appendChild(row('fp-body', el('div', 'fp-note', view.unknown)));
    if (view.open) drawEditor(panel, w, el, button, row);
    else if (view.piece) drawPiece(panel, view.piece, w, el, button, row);

    panel.addEventListener('click', onClick);
    panel.addEventListener('mousedown', function (e) { e.stopPropagation(); });

    return panel;
  }

  // Only what applies shows: with nothing selected, adding and checking; with a spot selected, its card with the few
  // things most changes need, and every finer tool folded under Fine tune until it is opened. Which folds are open is
  // the page's own, kept across redraws.
  function drawEditor(panel, w, el, button, row) {
    var body = row('fp-body');
    var sel = view.sel;

    if (view.note) body.appendChild(el('div', 'fp-note', view.note));
    if (view.problem) body.appendChild(el('div', 'fp-note fp-warn', view.problem));
    if (view.canNext) body.appendChild(button(w.next, 'next', true, ''));
    if (view.gapHint) body.appendChild(el('div', 'fp-note fp-warn', view.gapHint));
    if (view.placing || view.aligning) body.appendChild(button(w.cancel, 'cancel', true, 'fp-on', 'close'));
    if (sel) drawSelected(body, sel, w, el, button, row);

    body.appendChild(fold(w.add, 'add', addOpen, button));

    if (addOpen || isPlacingNew()) {
      var adds = row('fp-row');

      (view.types || []).forEach(function (type) { adds.appendChild(button(type.label, 'add|' + type.t, true, type.on ? 'fp-on' : '')); });
      body.appendChild(adds);
    }

    body.appendChild(fold(w.presets, 'presets', presetsOpen, button));

    if (presetsOpen) drawPresets(body, view.presets || {}, w, el, button, row);
    if (view.summary) body.appendChild(el('div', 'fp-small', view.summary));

    drawResetAll(body, w, el, button, row);

    if (view.notLive) body.appendChild(el('div', 'fp-small', view.notLive));

    panel.appendChild(body);
    panel.appendChild(row('fp-foot',
      button(w.undo, 'undo', !!view.canUndo, '', 'undo'),
      button(w.redo, 'redo', !!view.canRedo, ''),
      button(w.check, 'check', true, '', 'check'),
      button(view.snapLabel, 'snap', true, view.snap ? 'fp-on' : '')));
  }

  // Reset all asks once, in the panel. Any other button takes the question away.
  function drawResetAll(body, w, el, button, row) {
    if (!isAskingReset) {
      body.appendChild(button(w.resetAll, 'local|askreset', !!view.canResetAll, 'fp-danger'));

      return;
    }

    body.appendChild(el('div', 'fp-note fp-warn', w.resetAllAsk));
    body.appendChild(row('fp-row',
      button(w.resetAll, 'resetall', true, 'fp-danger fp-on'),
      button(w.cancel, 'local|keep', true, '', 'close')));
  }

  function fold(text, which, isOpen, button) {
    return button(text, 'local|' + which, true, isOpen ? 'fp-fold fp-open' : 'fp-fold', 'fold');
  }

  // The plugin keeps the picked preset, so Load and Update know which one. The typed name stays in the page until Save as new.
  function drawPresets(panel, presets, w, el, button, row) {
    var names = presets.names || [];
    var picks = row('fp-row');
    var box = el('input', 'fp-input');

    names.forEach(function (name) { picks.appendChild(button(name, 'presetpick|' + encodeURIComponent(name), true, name === presets.picked ? 'fp-on' : '')); });
    if (names.length) panel.appendChild(picks);
    if (presets.none) panel.appendChild(el('div', 'fp-small', presets.none));
    panel.appendChild(row('fp-row', button(w.loadPreset, 'presetload', !!presets.picked, ''), button(w.updatePreset, 'presetupdate', !!presets.picked, '')));
    box.setAttribute('type', 'text');
    box.setAttribute('maxlength', '40');
    box.setAttribute('placeholder', w.presetName);
    box.value = presetText;
    box.addEventListener('input', function () { presetText = box.value; });
    box.addEventListener('focus', function () { typing(true); });
    box.addEventListener('blur', function () { typing(false); });
    box.addEventListener('keydown', function (e) {
      if (e.key === 'Enter') send('presetnew|' + encodeURIComponent(presetText));
      if (e.key === 'Escape') box.blur();
    });
    panel.appendChild(row('fp-row', box, button(w.newPreset, 'presetnew', true, '')));
    if (presets.hint) panel.appendChild(el('div', 'fp-small', presets.hint));
  }

  function keepTyping(panel) {
    var box = panel.querySelector('.fp-input');

    if (box) box.focus();

    return !!box;
  }

  function drawSelected(body, sel, w, el, button, row) {
    var card = row('fp-card');

    card.appendChild(row('fp-head',
      row('fp-names',
        el('div', 'fp-sect', w.selection),
        row('fp-row', el('div', 'fp-name', sel.type), el('div', 'fp-pill', sel.state)),
        el('div', 'fp-small', sel.where),
        sel.placed ? el('div', 'fp-small', sel.placed) : null),
      button(w.deselect, 'deselect', true, 'fp-icon', 'close')));

    if (sel.lock) {
      card.appendChild(el('div', 'fp-note fp-lock', sel.lock.line));
      if (sel.lock.buy) card.appendChild(button(sel.lock.buy, 'buy', !!sel.lock.canBuy, 'fp-go'));
    }

    card.appendChild(row('fp-pair',
      button(sel.moving ? w.cancel : w.moveTo, sel.moving ? 'cancel' : 'move', true, sel.moving ? 'fp-on' : '', 'move'),
      button(sel.del, 'delete', !!sel.canDel, 'fp-danger')));

    if (sel.putBack) card.appendChild(button(w.putBack, 'putback', true, ''));

    if (sel.sizes && sel.sizes.length) {
      var sizes = row('fp-row');

      sel.sizes.forEach(function (size) { sizes.appendChild(button(size.label, 'size|' + size.t, true, size.on ? 'fp-on' : '')); });
      card.appendChild(el('div', 'fp-sect', w.size));
      card.appendChild(sizes);
    }

    card.appendChild(fold(w.fineTune, 'fine', fineOpen, button));

    // Line up with sits in Fine tune; while it waits for a click its button stays in view.
    if (fineOpen || view.aligning) drawFineTune(card, sel, w, el, button, row);

    body.appendChild(card);
  }

  // The furniture being placed anywhere, moved and turned with the same buttons a spot has.
  function drawPiece(panel, piece, w, el, button, row) {
    var card = row('fp-card', el('div', 'fp-sect', w.piece), el('div', 'fp-small', piece.hint));

    if (piece.keys) card.appendChild(el('div', 'fp-small', piece.keys));

    if (piece.set) card.appendChild(el('div', 'fp-small', piece.pos + '  ' + piece.turn));

    drawMoves(card, !!piece.set, !!piece.canTurn, !!piece.canRaise, w, el, button, row);
    card.appendChild(button(w.place, 'place', !!piece.set, 'fp-go'));
    panel.appendChild(row('fp-body', card));
  }

  function drawFineTune(card, sel, w, el, button, row) {
    card.appendChild(el('div', 'fp-small', sel.name));
    card.appendChild(el('div', 'fp-small', sel.pos + '  ' + sel.turn));
    drawMoves(card, true, true, true, w, el, button, row);
    card.appendChild(el('div', 'fp-sect', w.slide));
    card.appendChild(row('fp-pair',
      button(w.forward, 'slide|forward', true, '', 'away'), button(w.back, 'slide|back', true, '', 'near'),
      button(w.left, 'slide|left', true, '', 'left'), button(w.right, 'slide|right', true, '', 'right')));
    card.appendChild(el('div', 'fp-sect', w.beside));
    card.appendChild(row('fp-row', button(w.left, 'beside|left', true, ''), button(w.inFront, 'beside|front', true, ''), button(w.right, 'beside|right', true, '')));
    card.appendChild(button(w.lineUp, 'align', true, view.aligning ? 'fp-on' : ''));
  }

  // Laid out as the camera sees it: away is up on the screen and near is down, with the turns in the top corners.
  function drawMoves(card, canMove, canTurn, canRaise, w, el, button, row) {
    var steps = row('fp-grid');

    (view.steps || []).forEach(function (step, i) { steps.appendChild(button(step.label, 'step|' + i, true, step.on ? 'fp-on' : '')); });
    card.appendChild(el('div', 'fp-sect', w.step));
    card.appendChild(steps);
    if (view.stepHint) card.appendChild(el('div', 'fp-small', view.stepHint));
    card.appendChild(row('fp-grid',
      button(w.turnLeft, 'turn|-1', canTurn, '', 'turnLeft'), button(w.forward, 'nudge|forward', canMove, '', 'away'), button(w.turnRight, 'turn|1', canTurn, '', 'turnRight'),
      button(w.left, 'nudge|left', canMove, '', 'left'), button(w.back, 'nudge|back', canMove, '', 'near'), button(w.right, 'nudge|right', canMove, '', 'right')));
    card.appendChild(row('fp-pair',
      button(w.down, 'nudge|down', canRaise, '', 'down'), button(w.up, 'nudge|up', canRaise, '', 'up')));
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
    var wasAsking = isAskingReset;

    isAskingReset = act === 'local|askreset';

    if (act.indexOf('local|') === 0) {
      toggleFold(act.substring(6));

      return;
    }

    if (act === 'presetnew') act += '|' + encodeURIComponent(presetText);

    send(act);
    if (wasAsking) show(view);
  }

  // Folding a part of the panel open or shut changes nothing in the game, so the page redraws itself.
  function toggleFold(which) {
    if (which === 'fine') fineOpen = !fineOpen;
    if (which === 'add') addOpen = !addOpen;
    if (which === 'presets') presetsOpen = !presetsOpen;

    show(view);
  }

  // Only the parts of the view that changed come over; a part sent as null is gone.
  function update(delta) {
    var next = {};

    if (!view) return;

    Object.keys(view).forEach(function (key) { next[key] = view[key]; });
    Object.keys(delta).forEach(function (key) {
      if (delta[key] === null) delete next[key];
      else next[key] = delta[key];
    });
    show(next);
  }

  window.__slfloorplan = { show: show, update: update, stopTyping: stopTyping };

  // The game can run this script before the Toolkit's: the panel waits for it, and a view sent meanwhile is kept.
  (window.ExiledToolkitReady = window.ExiledToolkitReady || []).push(function (toolkit) {
    etk = toolkit;
    layoutWatch = etk.watchPages(LAYOUT_PAGE, onLayoutPage, { everyCheck: true });
    send('ready');
  });
})();

(() => {
  'use strict';
  const actions = ['page','selection'];
  const fallback = {page:'Alt+J',selection:'Alt+S'};
  function chord(event) {
    if (event.metaKey || event.getModifierState?.('AltGraph')) return '';
    const key = /^(?:Key[A-Z]|Digit[0-9]|F[1-9]|F1[01])$/.test(event.code)
      ? event.code.replace(/^(Key|Digit)/,'') : '';
    if (!key || !(event.ctrlKey || event.altKey || key.startsWith('F'))) return '';
    return [event.ctrlKey && 'Ctrl', event.altKey && 'Alt', event.shiftKey && 'Shift', key]
      .filter(Boolean).join('+');
  }
  function nativeKeys(list) {
    const get = name => list.find(item => item.name === name)?.shortcut || '';
    return {page:get('translate-page'),selection:get('selection')};
  }
  function custom(overrides, action) {
    return typeof overrides?.[action] === 'string';
  }
  function effective(native, overrides, action) {
    return custom(overrides,action) ? overrides[action] : native[action];
  }
  function resolve(native, overrides, key, useFallback = false) {
    if (!key) return;
    // An explicit override takes priority if the browser assignment later changes.
    return actions.find(action => overrides?.[action] === key) ||
      actions.find(action => !custom(overrides,action) &&
        (native?.[action] || (useFallback ? fallback[action] : '')) === key);
  }
  globalThis.QYKeys = Object.freeze({actions, fallback, chord, nativeKeys, custom, effective, resolve});
})();

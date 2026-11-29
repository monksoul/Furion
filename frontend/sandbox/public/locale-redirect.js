(function () {
  var base = new URL('.', window.location.href);
  var stored = null;
  try {
    stored = window.localStorage.getItem('furion.sandbox.locale');
  } catch (error) {
    stored = null;
  }
  var locale = stored === 'zh-CN' || stored === 'en'
    ? stored
    : ((navigator.languages || [navigator.language || 'en']).some(function (value) {
        return String(value).toLowerCase().indexOf('zh') === 0;
      }) ? 'zh-CN' : 'en');
  window.location.replace(new URL(locale + '/overview/', base).toString());
})();

// Clipboard for DevConsole in WebGL builds (see ConsoleClipboard.cs). The copy runs during the
// frame after the click, which browsers still count as the user's gesture.
mergeInto(LibraryManager.library, {
  DevConsole_CopyToClipboard: function (textPtr) {
    var text = UTF8ToString(textPtr);
    function fallback() {
      var area = document.createElement("textarea");
      area.value = text;
      area.setAttribute("readonly", "");
      area.style.position = "fixed";
      area.style.opacity = "0";
      document.body.appendChild(area);
      area.select();
      try { document.execCommand("copy"); } catch (e) { }
      document.body.removeChild(area);
    }
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(text).catch(fallback);
    } else {
      fallback();
    }
  }
});

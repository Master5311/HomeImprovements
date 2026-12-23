// Remembers the current theme in a cookie, so the static server-rendered pages (login, account)
// can be rendered in the same theme. The cookie is scoped to the app's base path.
window.hiTheme = {
    saveCookie: function (value) {
        var path = new URL(document.baseURI).pathname;
        var secure = location.protocol === "https:" ? "; secure" : "";
        document.cookie = "hi-theme=" + encodeURIComponent(value) + "; path=" + path
            + "; max-age=31536000; samesite=lax" + secure;
    }
};

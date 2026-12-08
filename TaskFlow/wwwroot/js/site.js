// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// Confirmations and auto-submit without inline on* handlers, so the Content Security Policy can forbid inline script.
// Usage: <form data-confirm="Sure?">, <button data-confirm="Sure?">, <input data-autosubmit>.
// Optional: data-confirm-title="..." (heading) and data-confirm-ok="..." (button text; default = the clicked button's text).
// The question is shown in TaskFlow's own dialog (tfConfirm below), not the browser's confirm().
document.addEventListener("submit", function (e) {
    var form = e.target;
    if (!form.matches("form[data-confirm]:not([data-confirm=\"\"])")) return;   // an empty data-confirm means no question
    if (form.dataset.confirmed) { delete form.dataset.confirmed; return; }   // answered yes: let it through
    e.preventDefault();
    var submitter = e.submitter;
    tfConfirm(form.dataset.confirm, form.dataset.confirmTitle, form.dataset.confirmOk || (submitter && submitter.textContent))
        .then(function (yes) {
            if (!yes) return;
            form.dataset.confirmed = "yes";
            submitter ? form.requestSubmit(submitter) : form.requestSubmit();   // keeps the clicked button's formaction/name
        });
});
document.addEventListener("click", function (e) {
    var el = e.target.closest("a[data-confirm]:not([data-confirm=\"\"]), button[data-confirm]:not([data-confirm=\"\"])");
    if (!el) return;
    if (el.dataset.confirmed) { delete el.dataset.confirmed; return; }
    e.preventDefault();
    tfConfirm(el.dataset.confirm, el.dataset.confirmTitle, el.dataset.confirmOk || el.textContent)
        .then(function (yes) {
            if (!yes) return;
            el.dataset.confirmed = "yes";
            el.click();   // replays the original click (submit button or link)
        });
});

// TaskFlow's confirm dialog: a native <dialog> (focus trap, Esc, screen readers) styled by theme.css.
// Returns a Promise<boolean>. Focus starts on Cancel so a stray Enter never confirms something destructive.
function tfConfirm(message, title, okText) {
    return new Promise(function (resolve) {
        var dialog = document.createElement("dialog");
        dialog.className = "tf-dialog";
        dialog.setAttribute("aria-labelledby", "tf-dialog-title");
        dialog.setAttribute("aria-describedby", "tf-dialog-message");
        dialog.innerHTML =
            '<div class="tf-dialog-icon" aria-hidden="true"><i class="bi bi-exclamation-triangle"></i></div>' +
            '<h2 class="tf-dialog-title" id="tf-dialog-title"></h2>' +
            '<p class="tf-dialog-message" id="tf-dialog-message"></p>' +
            '<div class="tf-dialog-actions">' +
            '<button type="button" class="btn btn-outline-secondary" value="cancel">Cancel</button>' +
            '<button type="button" class="btn btn-danger" value="ok"></button>' +
            '</div>';
        // Text only: messages can contain names typed by users.
        dialog.querySelector(".tf-dialog-title").textContent = title || "Are you sure?";
        dialog.querySelector(".tf-dialog-message").textContent = message || "";
        dialog.querySelector('[value="ok"]').textContent = (okText || "").trim() || "Yes, continue";

        var answered = false;
        function finish(yes) {
            if (answered) return;
            answered = true;
            dialog.close();
            dialog.remove();
            resolve(yes);
        }
        dialog.addEventListener("click", function (e) {
            if (e.target === dialog) return finish(false);          // click on the backdrop
            var button = e.target.closest("button");
            if (button) finish(button.value === "ok");
        });
        dialog.addEventListener("cancel", function () { finish(false); });   // Esc
        document.body.appendChild(dialog);
        dialog.showModal();
        dialog.querySelector('[value="cancel"]').focus();
    });
}
document.addEventListener("change", function (e) {
    // requestSubmit (not submit) so submit handlers such as data-ajax below still run.
    if (e.target.matches("[data-autosubmit]") && e.target.form) e.target.form.requestSubmit();
});

// <form data-ajax="#card">: posted in the background; the server answers with the new HTML for #card, which replaces it
// (no page reload). A refusal comes in the X-Message header and shows as a toast. Focus returns to the same control.
document.addEventListener("submit", function (e) {
    var form = e.target;
    if (!form.matches("form[data-ajax]") || e.defaultPrevented) return;
    e.preventDefault();
    var target = document.querySelector(form.dataset.ajax);
    var focusId = document.activeElement && document.activeElement.id;
    fetch(form.action, { method: "POST", body: new FormData(form), headers: { "X-Requested-With": "fetch" } })
        .then(function (response) {
            // Redirected (e.g. signed out meanwhile): reload, so the login page shows properly instead of inside the card.
            if (response.redirected) { window.location.reload(); throw new Error("redirected"); }
            var message = response.headers.get("X-Message");
            if (message) toastr.error(decodeURIComponent(message));
            if (!response.ok) throw new Error(message ? "shown" : response.status);   // the reason was already shown
            return response.text();
        })
        .then(function (html) {
            target.outerHTML = html;
            var again = focusId && document.getElementById(focusId);
            if (again) again.focus();
        })
        .catch(function (err) { if (err.message !== "shown" && err.message !== "redirected") toastr.error("That didn't save. Check your connection and try again."); });
});

// Theme: light, dark or system (follows the device, live). Saved per browser; _ThemeScript applies it on load.
(function () {
    var media = window.matchMedia("(prefers-color-scheme: dark)");
    function apply() {
        var choice = localStorage.getItem("tf-theme") || "system";
        var dark = choice === "dark" || (choice === "system" && media.matches);
        document.documentElement.setAttribute("data-theme", dark ? "dark" : "light");
        document.querySelectorAll("[data-theme-choice]").forEach(function (b) {
            b.setAttribute("aria-pressed", String(b.dataset.themeChoice === choice));
        });
    }
    media.addEventListener("change", apply);
    document.addEventListener("click", function (e) {
        var button = e.target.closest("[data-theme-choice]");
        if (!button) return;
        localStorage.setItem("tf-theme", button.dataset.themeChoice);
        // Logged in (the layout has a token form): save it on the account too, so other devices follow.
        var token = document.querySelector("#tf-antiforgery input[name=__RequestVerificationToken]");
        if (token)
            fetch("/Identity/Account/Profile?handler=Theme", {
                method: "POST",
                headers: { "RequestVerificationToken": token.value, "Content-Type": "application/x-www-form-urlencoded" },
                body: "theme=" + encodeURIComponent(button.dataset.themeChoice)
            });
        apply();
    });
    document.addEventListener("DOMContentLoaded", apply);
})();

// Colour pickers with data-contrast-hint: warn when the colour would be hard to see on the light or dark page.
// Badge text picks dark or white by itself (ColorHelper), so only the colour against the page matters here.
(function () {
    function luminance(hex) {
        return [1, 3, 5].map(function (i) {
            var c = parseInt(hex.substr(i, 2), 16) / 255;
            return c <= 0.03928 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
        }).reduce(function (sum, c, i) { return sum + c * [0.2126, 0.7152, 0.0722][i]; }, 0);
    }
    function contrast(a, b) {
        var la = luminance(a), lb = luminance(b);
        return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05);
    }
    function check(input) {
        var hint = document.getElementById(input.dataset.contrastHint);
        if (!hint || !/^#[0-9a-f]{6}$/i.test(input.value)) return;
        var onDark = contrast(input.value, "#23221f"), onLight = contrast(input.value, "#ffffff");
        hint.textContent = onDark < 1.6 ? "This colour is very dark: it will be hard to see in dark mode."
            : onLight < 1.3 ? "This colour is very light: it will be hard to see in light mode."
            : "";
        hint.classList.toggle("text-warning", hint.textContent !== "");
    }
    document.addEventListener("input", function (e) {
        if (e.target.matches && e.target.matches("[data-contrast-hint]")) check(e.target);
    });
    document.addEventListener("DOMContentLoaded", function () {
        document.querySelectorAll("[data-contrast-hint]").forEach(check);
    });
})();

// Sidebar company logo: a wide logo usually spells the company name already, so the name beside it is hidden; a square icon keeps it.
(function () {
    function fit(img) {
        if (img.naturalWidth > img.naturalHeight * 2.2 && img.nextElementSibling) img.nextElementSibling.hidden = true;
    }
    document.addEventListener("DOMContentLoaded", function () {
        document.querySelectorAll(".tf-sidebar-logo .tf-company-logo").forEach(function (img) {
            if (img.complete) fit(img); else img.addEventListener("load", function () { fit(img); });
        });
    });
})();

// Show/hide password: <button data-password-toggle="inputId">.
document.addEventListener("click", function (e) {
    var button = e.target.closest("[data-password-toggle]");
    if (!button) return;
    var input = document.getElementById(button.dataset.passwordToggle);
    var show = input.type === "password";
    input.type = show ? "text" : "password";
    button.setAttribute("aria-pressed", String(show));
    button.setAttribute("aria-label", show ? "Hide password" : "Show password");
    button.querySelector("i").className = show ? "bi bi-eye-slash" : "bi bi-eye";
});

// Rows and cards with data-href open that page when clicked anywhere, except on their own links, buttons, menus and
// form controls. The name inside stays a real link for keyboards and screen readers. Ctrl/⌘ or middle click: new tab.
(function () {
    // Real controls only: a whole list can sit inside a form (e.g. the backlog's "add selected to sprint").
    var own = "a, button, input, select, textarea, label, .dropdown-menu, [data-bs-toggle]";
    function open(e) {
        var box = e.target.closest("[data-href]");
        if (!box || e.target.closest(own) || String(window.getSelection())) return;   // selecting text isn't a click
        if (e.ctrlKey || e.metaKey || e.button === 1) window.open(box.dataset.href, "_blank", "noopener");
        else window.location.href = box.dataset.href;
    }
    document.addEventListener("click", open);
    document.addEventListener("auxclick", function (e) { if (e.button === 1) open(e); });
})();

// Bootstrap tooltips (e.g. the 🔒 "Waits on: ..." on blocked tasks); the title attribute still works without them.
document.addEventListener("DOMContentLoaded", function () {
    if (window.bootstrap) document.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(function (el) { new bootstrap.Tooltip(el); });
});

// Task list "with selected" (#bulk-form): select all, live count, Apply only when something is ticked.
document.addEventListener("change", function (e) {
    if (!e.target.matches("#bulk-all, .bulk-pick")) return;
    var picks = document.querySelectorAll(".bulk-pick");
    if (e.target.id === "bulk-all") picks.forEach(function (p) { p.checked = e.target.checked; });
    var count = Array.prototype.filter.call(picks, function (p) { return p.checked; }).length;
    document.getElementById("bulk-count").textContent = count;
    document.getElementById("bulk-apply").disabled = count === 0;
    var all = document.getElementById("bulk-all");
    all.checked = count === picks.length;
    all.indeterminate = count > 0 && count < picks.length;
});

// Running timers ([data-timer-since] = start time, ISO UTC): show elapsed h:mm:ss, every second.
(function () {
    function tick() {
        document.querySelectorAll("[data-timer-since]").forEach(function (el) {
            var s = Math.max(0, Math.floor((Date.now() - Date.parse(el.dataset.timerSince)) / 1000));
            el.textContent = Math.floor(s / 3600) + ":" + String(Math.floor(s / 60) % 60).padStart(2, "0") + ":" + String(s % 60).padStart(2, "0");
        });
    }
    document.addEventListener("DOMContentLoaded", function () { tick(); setInterval(tick, 1000); });
})();

// Attachment thumbnails that aren't really images (the server won't show them) fall back to a plain file icon.
document.addEventListener("error", function (e) {
    if (!e.target.matches || !e.target.matches(".tf-attachment-thumb")) return;
    var icon = document.createElement("i");
    icon.className = "bi bi-file-earmark text-secondary";
    icon.style.fontSize = "40px";
    e.target.replaceWith(icon);
}, true);

// [data-print] buttons (receipts): open the browser's print dialog ("Save as PDF" is one of its printers).
document.addEventListener("click", function (e) {
    if (e.target.closest("[data-print]")) window.print();
});

// Announcements (_Announcements): closing one hides it in this browser for good.
(function () {
    function key(id) { return "tf-announcement-" + id; }
    document.querySelectorAll("[data-announcement]").forEach(function (banner) {
        var id = banner.dataset.announcement;
        try { if (localStorage.getItem(key(id))) { banner.remove(); return; } } catch (e) { }
        banner.querySelector(".btn-close").addEventListener("click", function () {
            try { localStorage.setItem(key(id), "1"); } catch (e) { }
            banner.remove();
        });
    });
})();

// Help page search: shows only the topics whose text has every typed word.
(function () {
    var box = document.getElementById("help-search");
    if (!box) return;
    box.addEventListener("input", function () {
        var words = box.value.toLowerCase().split(/\s+/).filter(Boolean), shown = 0;
        document.querySelectorAll("[data-help-section]").forEach(function (s) {
            var text = s.textContent.toLowerCase();
            var hit = words.every(function (w) { return text.indexOf(w) >= 0; });
            s.classList.toggle("d-none", !hit);
            var link = document.querySelector('[data-help-link="' + s.dataset.helpSection + '"]');
            if (link) link.classList.toggle("d-none", !hit);
            if (hit) shown++;
        });
        document.getElementById("help-none").classList.toggle("d-none", shown > 0);
    });
})();

// Keyboard shortcuts (list: press ? — _Shortcuts.cshtml). Letters are ignored while typing in a box or with a dialog open.
(function () {
    var goPressed = 0;
    function search() { var box = document.querySelector(".tf-search-input"); if (box) { box.focus(); box.select(); } }
    document.addEventListener("keydown", function (e) {
        if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "k") { e.preventDefault(); search(); return; }
        if (e.key === "Escape" && e.target.matches && e.target.matches("input, textarea, select")) { e.target.blur(); return; }
        if (e.ctrlKey || e.metaKey || e.altKey || e.defaultPrevented || e.repeat) return;
        if (e.target.closest && e.target.closest("input, textarea, select, [contenteditable], .modal.show, .dropdown-menu.show")) return;
        var key = e.key.toLowerCase();
        if (goPressed && Date.now() - goPressed < 1500) {
            goPressed = 0;
            var link = document.querySelector('[data-go="' + key + '"]');
            if (link) { e.preventDefault(); location.href = link.href; }
            return;
        }
        if (key === "g") { goPressed = Date.now(); return; }
        if (key === "/") { e.preventDefault(); search(); }
        else if (key === "n") { var add = document.querySelector("[data-shortcut-new]"); if (add) { e.preventDefault(); location.href = add.href; } }
        else if (e.key === "?") { var dlg = document.getElementById("shortcuts-dialog"); if (dlg) bootstrap.Modal.getOrCreateInstance(dlg).show(); }
    });
})();

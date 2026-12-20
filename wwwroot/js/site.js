// ============================================================
// Building Management — Site-wide helpers
// ============================================================
(function () {
    'use strict';

    // ============================================================
    // Global helpers — متاحة لكل السكربتات
    // ============================================================
    window.bmHelpers = {
        // جلب Anti-Forgery Token من أي صفحة
        getAntiForgeryToken() {
            const el = document.querySelector('input[name="__RequestVerificationToken"]');
            return el ? el.value : '';
        },

        // تنسيق العملة
        formatCurrency(n) {
            return new Intl.NumberFormat('ar-EG', {
                minimumFractionDigits: 2,
                maximumFractionDigits: 2
            }).format(n);
        },

        // Confirm Dialog موحّد
        confirm(message) {
            return window.confirm(message);
        }
    };

    // ============================================================
    // Bootstrap Tooltips — تفعيل تلقائي
    // ============================================================
    function initTooltips() {
        if (typeof bootstrap === 'undefined') return;
        document.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(el => {
            // تجنب التكرار
            if (el._tooltipInitialized) return;
            new bootstrap.Tooltip(el);
            el._tooltipInitialized = true;
        });
    }

    // شغّل بعد التحميل
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initTooltips);
    } else {
        initTooltips();
    }

    // ============================================================
    // Auto-dismiss Alerts بعد 6 ثواني
    // ============================================================
    document.addEventListener('DOMContentLoaded', () => {
        document.querySelectorAll('.alert-dismissible').forEach(alert => {
            setTimeout(() => {
                if (alert.parentElement) {
                    const bsAlert = bootstrap.Alert.getOrCreateInstance(alert);
                    bsAlert.close();
                }
            }, 6000);
        });
    });

    console.log('[BM] site.js loaded');
})();// Theme switcher (persisted locally; cookie mirrors localStorage for server-side restore on sign-in)
(() => {
  const KEY = "bm-theme";
  const COOKIE = "bm_theme";
  const ALLOWED = new Set(["green", "light", "dark", "ocean"]);
  const setCookie = (name, value) => {
    try { document.cookie = name + "=" + encodeURIComponent(value) + "; path=/; max-age=31536000; samesite=lax"; } catch (e) { /* ignore */ }
  };
  const getCookie = (name) => {
    try {
      const m = document.cookie.match(new RegExp("(?:^|;\\s*)" + name + "=([^;]+)"));
      return m ? decodeURIComponent(m[1]) : null;
    } catch (e) { return null; }
  };
  const apply = (theme) => {
    const t = ALLOWED.has(theme) ? theme : "green";
    document.documentElement.setAttribute("data-bm-theme", t);
    try { localStorage.setItem(KEY, t); } catch (e) { /* ignore */ }
    setCookie(COOKIE, t);
    const sel = document.getElementById("bmThemeSelect");
    if (sel && sel.value !== t) sel.value = t;
  };
  const init = () => {
    const sel = document.getElementById("bmThemeSelect");
    if (!sel) return;
    let saved = "green";
    try { saved = localStorage.getItem(KEY) || getCookie(COOKIE) || "green"; } catch (e) { saved = getCookie(COOKIE) || "green"; }
    if (!ALLOWED.has(saved)) saved = "green";
    sel.value = saved;
    sel.addEventListener("change", () => apply(sel.value));
  };
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init);
  else init();
  // Ensure attribute/localStorage/cookie stay consistent even if only inline head script ran.
  try { apply(localStorage.getItem(KEY) || getCookie(COOKIE) || document.documentElement.getAttribute("data-bm-theme") || "green"); } catch (e) { /* ignore */ }
})();

// Delegated actions for data-action/data-args attributes (replaces inline handlers).
// The registry (bmActions) maps data-action names to handler functions.
// Handlers receive the data-args values followed by the triggering element
// (the element carrying data-action), so handlers written against the old
// inline `this` parameter keep working.
var bmActions = (function () {
    function forward(name) {
        return function () {
            return window[name].apply(null, arguments);
        };
    }
    var actions = {
        selectContext: forward('selectContext'),
        openQuickQrModal: forward('openQuickQrModal'),
        copyQuickUrl: forward('copyQuickUrl'),
        generateQuickQr: forward('generateQuickQr'),
        resetQuickQrForm: forward('resetQuickQrForm'),
        downloadRecoveryQr: forward('downloadRecoveryQr'),
        copyRecoveryUrl: forward('copyRecoveryUrl'),
        downloadQr: forward('downloadQr'),
        copyImageToClipboard: forward('copyImageToClipboard'),
        copyText: forward('copyText'),
        copyMsg: forward('copyMsg'),
        generateQuickQrFromDetails: forward('generateQuickQrFromDetails'),
        openApartmentDetails: forward('openApartmentDetails'),
        sendWelcomeFromDetails: forward('sendWelcomeFromDetails'),
        openQuickQrFromDetails: forward('openQuickQrFromDetails'),
        enableApartment: forward('enableApartment'),
        openApartment: forward('openApartment'),
        closeApartment: forward('closeApartment'),
        disableApartment: forward('disableApartment'),
        disableResident: forward('disableResident'),
        deleteResident: forward('deleteResident'),
        selectAll: forward('selectAll'),
        selectAllCols: forward('selectAllCols'),
        expandAll: forward('expandAll'),
        collapseAll: forward('collapseAll'),
        clearAll: forward('clearAll'),
        openEdit: forward('openEdit'),
        applyTemplate: forward('applyTemplate'),
        togglePassword: forward('togglePassword'),
        handleReceiptUpload: forward('handleReceiptUpload'),
        print: forward('print')
    };
    actions.confirm = function (element) {
        return window.confirm(element.getAttribute('data-confirm'));
    };
    actions.submitForm = function (element) {
        if (element && element.form) element.form.submit();
    };
    actions.clickReceiptFile = function () {
        var input = document.getElementById('receiptFile');
        if (input) input.click();
    };
    actions.copyLink = function () {
        var linkBox = document.getElementById('linkBox');
        if (linkBox) navigator.clipboard.writeText(linkBox.value);
    };
    actions.setTenantCheck = function (element) {
        var checked = element ? element.checked : true;
        document.querySelectorAll('[name=tenantIds]').forEach(function (input) { input.checked = checked; });
    };
    actions.navigate = function (element) {
        if (element && element.value) window.location.href = element.value;
    };
    return actions;
})();

function bmDispatchAction(event) {
    var target = event.target;
    if (!target || !target.closest) return;
    var element = target.closest('[data-action]');
    if (!element) return;
    // Form-level confirm actions are handled by the submit listener so a
    // submit button's click does not show the dialog twice.
    if (event.type === 'click' && element.tagName === 'FORM') return;
    // Selects, textareas and non-button inputs act on change, not on click:
    // a click only opens the picker and must not submit/navigate yet.
    if (event.type === 'click') {
        var tag = element.tagName;
        if (tag === 'SELECT' || tag === 'TEXTAREA') return;
        if (tag === 'INPUT') {
            var type = (element.getAttribute('type') || 'text').toLowerCase();
            if (type !== 'button' && type !== 'submit' && type !== 'reset' && type !== 'image') return;
        }
    }
    // Change events bubble from inner fields; only the element that declares
    // the action may handle its own change (a form-level confirm must not
    // re-run when a select inside it changes).
    if (event.type === 'change' && element !== target) return;
    var actionName = element.getAttribute('data-action');
    var handler = bmActions[actionName];
    if (typeof handler !== 'function') return;
    var args = [];
    var rawArgs = element.getAttribute('data-args');
    if (rawArgs) {
        try { args = JSON.parse(rawArgs); } catch (error) { return; }
    }
    var result = handler.apply(null, args.concat([element]));
    if (result === false && event.cancelable) event.preventDefault();
}
['click', 'submit', 'change'].forEach(function (type) {
    document.addEventListener(type, bmDispatchAction);
});


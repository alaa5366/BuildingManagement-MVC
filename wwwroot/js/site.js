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

// Delegated actions for data-action/data-args attributes (replaces inline handlers that carry server data).
document.addEventListener('click', function (event) {
    var element = event.target.closest('[data-action]');
    if (!element) return;
    var handler = window[element.getAttribute('data-action')];
    if (typeof handler !== 'function') return;
    var args = [];
    try { args = JSON.parse(element.getAttribute('data-args') || '[]'); } catch (error) { return; }
    handler.apply(null, args);
});


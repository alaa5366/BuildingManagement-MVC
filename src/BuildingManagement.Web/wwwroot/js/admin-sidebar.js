/**
 * Admin Sidebar — Toggle + Mobile + Persistence
 */
(function () {
    'use strict';

    const STORAGE_KEY = 'bm_sidebar_collapsed';
    const MOBILE_BREAKPOINT = 992;

    const body = document.body;
    const toggleBtn = document.getElementById('sidebarToggle');
    const overlay = document.getElementById('sidebarOverlay');

    function isMobile() {
        return window.innerWidth < MOBILE_BREAKPOINT;
    }

    function setExpanded(expanded) {
        if (toggleBtn) toggleBtn.setAttribute('aria-expanded', expanded ? 'true' : 'false');
    }

    // Restore the saved desktop state, but never keep the collapsed desktop
    // presentation when the drawer is displayed on a narrow screen.
    function restoreState() {
        if (isMobile()) {
            body.classList.remove('sidebar-collapsed');
            setExpanded(body.classList.contains('sidebar-mobile-open'));
            return;
        }

        let collapsed = false;
        try {
            collapsed = localStorage.getItem(STORAGE_KEY) === 'true';
        } catch (_) {
            // Storage can be unavailable in privacy-restricted browser contexts.
        }
        body.classList.toggle('sidebar-collapsed', collapsed);
        setExpanded(!collapsed);
    }

    function toggleSidebar() {
        if (isMobile()) {
            const opened = body.classList.toggle('sidebar-mobile-open');
            setExpanded(opened);
            return;
        }

        const collapsed = body.classList.toggle('sidebar-collapsed');
        try {
            localStorage.setItem(STORAGE_KEY, collapsed ? 'true' : 'false');
        } catch (_) {
            // The sidebar remains usable even when persistence is unavailable.
        }
        setExpanded(!collapsed);
    }

    function closeMobileDrawer() {
        body.classList.remove('sidebar-mobile-open');
        setExpanded(false);
    }

    if (toggleBtn) toggleBtn.addEventListener('click', toggleSidebar);
    if (overlay) overlay.addEventListener('click', closeMobileDrawer);

    document.querySelectorAll('.sidebar-nav .nav-link').forEach(link => {
        link.addEventListener('click', () => {
            if (isMobile()) closeMobileDrawer();
        });
    });

    document.addEventListener('keydown', event => {
        if (event.key === 'Escape' && body.classList.contains('sidebar-mobile-open')) {
            closeMobileDrawer();
        }
    });

    let resizeTimer;
    window.addEventListener('resize', () => {
        clearTimeout(resizeTimer);
        resizeTimer = setTimeout(() => {
            if (isMobile()) {
                body.classList.remove('sidebar-collapsed');
                setExpanded(body.classList.contains('sidebar-mobile-open'));
            } else {
                closeMobileDrawer();
                restoreState();
            }
        }, 150);
    });

    restoreState();
})();

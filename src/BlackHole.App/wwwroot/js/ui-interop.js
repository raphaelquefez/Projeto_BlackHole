window.blackHoleUi = (() => {
    let dotNetHelper = null;

    function onKeyDown(e) {
        if (!dotNetHelper) return;
        if (e.ctrlKey || e.altKey || e.metaKey) return;

        const target = e.target;
        if (target) {
            const tag = target.tagName;
            if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable) {
                if (e.key === 'Escape') {
                    target.blur();
                }
                return;
            }
        }

        const key = e.key.toLowerCase();
        if (key === 'k') {
            e.preventDefault();
            dotNetHelper.invokeMethodAsync('OnShortcutKey', 'Konfig');
        } else if (key === 'c') {
            e.preventDefault();
            dotNetHelper.invokeMethodAsync('OnShortcutKey', 'Chat');
        } else if (key === 't') {
            e.preventDefault();
            dotNetHelper.invokeMethodAsync('OnShortcutKey', 'Telemetria');
        } else if (e.key === 'Escape') {
            e.preventDefault();
            dotNetHelper.invokeMethodAsync('OnShortcutKey', 'Entry');
        }
    }

    return {
        registerShortcuts(helper) {
            dotNetHelper = helper;
            window.removeEventListener('keydown', onKeyDown);
            window.addEventListener('keydown', onKeyDown);
        },

        unregisterShortcuts() {
            window.removeEventListener('keydown', onKeyDown);
            dotNetHelper = null;
        },

        pulsePillAndFocus(pillId, headingId) {
            if (pillId) {
                const btn = document.getElementById(pillId);
                if (btn) {
                    btn.classList.remove('pulsing');
                    void btn.offsetWidth;
                    btn.classList.add('pulsing');
                    setTimeout(() => btn.classList.remove('pulsing'), 980);
                }
            }

            requestAnimationFrame(() => {
                const heading = headingId ? document.getElementById(headingId) : null;
                if (heading) {
                    heading.focus({ preventScroll: true });
                }
            });
        }
    };
})();

window.blackHoleUi = (() => {
    let dotNetHelper = null;
    const carousels = new Map();

    function prefersReducedMotion() {
        return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    }

    function syncRangeVisual(el) {
        const min = parseFloat(el.min);
        const max = parseFloat(el.max);
        const val = parseFloat(el.value);
        if (!Number.isNaN(min) && !Number.isNaN(max) && max > min && !Number.isNaN(val)) {
            const pct = Math.max(0, Math.min(100, ((val - min) / (max - min)) * 100));
            el.style.setProperty('--slider-progress', pct.toFixed(1) + '%');
        }
        const combo = el.closest('.bh-slider-combo');
        if (combo) {
            const numInput = combo.querySelector('.bh-num-compact');
            if (numInput && document.activeElement !== numInput) {
                const stopsAttr = el.getAttribute('data-stops');
                if (stopsAttr) {
                    const stops = stopsAttr.split(',');
                    const idx = Math.round(val);
                    if (idx >= 0 && idx < stops.length) {
                        numInput.value = stops[idx];
                    }
                } else {
                    numInput.value = el.value;
                }
            }
        }
    }

    document.addEventListener('input', (e) => {
        const target = e.target;
        if (target && target.classList && target.classList.contains('bh-range')) {
            syncRangeVisual(target);
        }
    }, { passive: true });

    let tooltipEl = null;

    function ensureTooltipEl() {
        if (!tooltipEl) {
            tooltipEl = document.createElement('div');
            tooltipEl.id = 'bh-floating-tooltip';
            tooltipEl.className = 'bh-floating-tooltip';
            tooltipEl.setAttribute('role', 'tooltip');
            document.body.appendChild(tooltipEl);
        }
        return tooltipEl;
    }

    function showTooltip(anchor) {
        const text = anchor.getAttribute('data-tip');
        if (!text) return;

        const el = ensureTooltipEl();
        el.textContent = text;
        el.setAttribute('data-visible', 'true');

        const rect = anchor.getBoundingClientRect();
        const tipRect = el.getBoundingClientRect();
        const margin = 8;

        let top = rect.top - tipRect.height - margin;
        if (top < margin) {
            top = rect.bottom + margin;
        }

        let left = rect.left + (rect.width / 2) - (tipRect.width / 2);
        left = Math.max(margin, Math.min(window.innerWidth - tipRect.width - margin, left));

        el.style.top = Math.round(top) + 'px';
        el.style.left = Math.round(left) + 'px';
    }

    function hideTooltip() {
        if (tooltipEl) {
            tooltipEl.removeAttribute('data-visible');
        }
    }

    document.addEventListener('mouseover', (e) => {
        const tip = e.target && e.target.closest ? e.target.closest('.bh-help-tip') : null;
        if (tip) showTooltip(tip);
    });

    document.addEventListener('mouseout', (e) => {
        const tip = e.target && e.target.closest ? e.target.closest('.bh-help-tip') : null;
        if (tip) hideTooltip();
    });

    document.addEventListener('focusin', (e) => {
        const tip = e.target && e.target.closest ? e.target.closest('.bh-help-tip') : null;
        if (tip) showTooltip(tip);
    });

    document.addEventListener('focusout', (e) => {
        const tip = e.target && e.target.closest ? e.target.closest('.bh-help-tip') : null;
        if (tip) hideTooltip();
    });

    let hotkeyCaptureState = null;

    function onKeyDown(e) {
        if (hotkeyCaptureState) return;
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
        } else if (key === 'v') {
            e.preventDefault();
            dotNetHelper.invokeMethodAsync('OnShortcutKey', 'Voz');
        } else if (key === 't') {
            e.preventDefault();
            dotNetHelper.invokeMethodAsync('OnShortcutKey', 'Telemetria');
        } else if (e.key === 'Escape') {
            e.preventDefault();
            dotNetHelper.invokeMethodAsync('OnShortcutKey', 'Entry');
        }
    }

    function getNearestSlideIndex(track) {
        const slides = Array.from(track.children);
        if (!slides.length) return 0;

        const trackCenter = track.scrollLeft + track.clientWidth / 2;
        let bestIdx = 0;
        let bestDist = Infinity;

        for (let i = 0; i < slides.length; i++) {
            const slide = slides[i];
            const slideCenter = slide.offsetLeft + slide.offsetWidth / 2;
            const dist = Math.abs(slideCenter - trackCenter);
            if (dist < bestDist) {
                bestDist = dist;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    const THEME_STORAGE_KEY = 'bh-theme';

    function applyTheme(theme) {
        const normalized = theme === 'dark' ? 'dark' : 'light';
        document.documentElement.setAttribute('data-theme', normalized);
        try {
            localStorage.setItem(THEME_STORAGE_KEY, normalized);
        } catch {
        }
        return normalized;
    }

    (function bootstrapTheme() {
        try {
            const saved = localStorage.getItem(THEME_STORAGE_KEY);
            if (saved === 'dark' || saved === 'light') {
                applyTheme(saved);
            }
        } catch {
        }
    })();

    return {
        initTheme() {
            let saved = 'light';
            try {
                saved = localStorage.getItem(THEME_STORAGE_KEY) || document.documentElement.getAttribute('data-theme') || 'light';
            } catch {
            }
            return applyTheme(saved);
        },

        toggleTheme() {
            const current = document.documentElement.getAttribute('data-theme') === 'dark' ? 'dark' : 'light';
            return applyTheme(current === 'dark' ? 'light' : 'dark');
        },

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
        },

        initCarousel(trackId, helper, prevBtnId, nextBtnId) {
            this.disposeCarousel(trackId);

            const track = document.getElementById(trackId);
            if (!track) return;

            const state = {
                track,
                helper,
                prevBtnId,
                nextBtnId,
                pendingTarget: null,
                requestedAtScrollLeft: null,
                settledIndex: 0,
                activeMarkerIndex: 0,
                rafId: null,
                debounceTimer: null,
                supportsScrollEnd: 'onscrollend' in window
            };

            const syncMarkers = (idx) => {
                if (state.activeMarkerIndex === idx) return;
                state.activeMarkerIndex = idx;
                const root = track.closest('[data-konfig-carousel]');
                if (!root) return;
                const markers = root.querySelectorAll('[data-slide-marker]');
                markers.forEach((btn, i) => {
                    if (i === idx) {
                        btn.setAttribute('aria-current', 'true');
                    } else {
                        btn.removeAttribute('aria-current');
                    }
                });
            };

            const onSettle = () => {
                if (state.requestedAtScrollLeft !== null &&
                    Math.abs(track.scrollLeft - state.requestedAtScrollLeft) < 2 &&
                    state.pendingTarget !== null &&
                    getNearestSlideIndex(track) !== state.pendingTarget) {
                    return;
                }

                const idx = getNearestSlideIndex(track);
                state.pendingTarget = null;
                state.requestedAtScrollLeft = null;
                syncMarkers(idx);

                const slidesCount = track.children.length;
                const prevBtn = document.getElementById(prevBtnId);
                const nextBtn = document.getElementById(nextBtnId);

                if (idx === 0 && prevBtn && document.activeElement === prevBtn && nextBtn) {
                    nextBtn.focus({ preventScroll: true });
                } else if (idx === slidesCount - 1 && nextBtn && document.activeElement === nextBtn && prevBtn) {
                    prevBtn.focus({ preventScroll: true });
                }

                if (idx !== state.settledIndex) {
                    state.settledIndex = idx;
                    if (helper) {
                        helper.invokeMethodAsync('OnCarouselSettled', idx);
                    }
                }
            };

            const onScroll = () => {
                if (state.pendingTarget === null && state.rafId === null) {
                    state.rafId = requestAnimationFrame(() => {
                        state.rafId = null;
                        syncMarkers(getNearestSlideIndex(track));
                    });
                }

                if (!state.supportsScrollEnd) {
                    clearTimeout(state.debounceTimer);
                    state.debounceTimer = setTimeout(onSettle, 130);
                }
            };

            track.addEventListener('scroll', onScroll, { passive: true });
            if (state.supportsScrollEnd) {
                track.addEventListener('scrollend', onSettle);
            }

            state.cleanup = () => {
                track.removeEventListener('scroll', onScroll);
                if (state.supportsScrollEnd) {
                    track.removeEventListener('scrollend', onSettle);
                }
                if (state.rafId !== null) cancelAnimationFrame(state.rafId);
                clearTimeout(state.debounceTimer);
            };

            carousels.set(trackId, state);
        },

        stepCarousel(trackId, delta) {
            const state = carousels.get(trackId);
            if (!state) return 0;

            const slides = state.track.children;
            if (!slides.length) return 0;

            const baseIndex = state.pendingTarget !== null
                ? state.pendingTarget
                : getNearestSlideIndex(state.track);
            const targetIndex = Math.max(0, Math.min(slides.length - 1, baseIndex + delta));
            this.scrollToSlide(trackId, targetIndex);
            return targetIndex;
        },

        scrollToSlide(trackId, index) {
            const state = carousels.get(trackId);
            if (!state) return;

            const slides = state.track.children;
            if (index < 0 || index >= slides.length) return;

            const slide = slides[index];
            const targetLeft = slide.offsetLeft - state.track.offsetLeft;

            state.pendingTarget = index;
            state.requestedAtScrollLeft = state.track.scrollLeft;

            const root = state.track.closest('[data-konfig-carousel]');
            if (root) {
                const markers = root.querySelectorAll('[data-slide-marker]');
                markers.forEach((btn, i) => {
                    if (i === index) btn.setAttribute('aria-current', 'true');
                    else btn.removeAttribute('aria-current');
                });
            }
            state.activeMarkerIndex = index;

            if (Math.abs(state.track.scrollLeft - targetLeft) < 2) {
                state.pendingTarget = null;
                state.requestedAtScrollLeft = null;
                state.settledIndex = index;
                return;
            }

            state.track.scrollTo({
                left: targetLeft,
                behavior: prefersReducedMotion() ? 'instant' : 'smooth'
            });

            if (prefersReducedMotion()) {
                state.pendingTarget = null;
                state.requestedAtScrollLeft = null;
                state.settledIndex = index;
            }
        },

        disposeCarousel(trackId) {
            const existing = carousels.get(trackId);
            if (existing) {
                existing.cleanup();
                carousels.delete(trackId);
            }
        },

        async copyText(text) {
            if (navigator.clipboard && navigator.clipboard.writeText) {
                await navigator.clipboard.writeText(text);
                return true;
            }
            return false;
        },

        startHotkeyCapture(helper, targetName) {
            this.stopHotkeyCapture();

            const handler = (e) => {
                e.preventDefault();
                e.stopPropagation();

                if (e.key === 'Escape') {
                    this.stopHotkeyCapture();
                    helper.invokeMethodAsync('OnHotkeyCaptureCancelled');
                    return;
                }

                // Ignora teclas puramente modificadoras
                if (['Control', 'Alt', 'Shift', 'Meta'].includes(e.key)) {
                    return;
                }

                const vk = e.keyCode || 0;
                if (!vk) return;

                let label = e.key;
                if (label === ' ') label = 'Space';
                else if (label.length === 1) label = label.toUpperCase();

                this.stopHotkeyCapture();
                helper.invokeMethodAsync('OnHotkeyCaptured', targetName, !!e.ctrlKey, !!e.altKey, !!e.shiftKey, vk, label);
            };

            hotkeyCaptureState = { handler };
            window.addEventListener('keydown', handler, true);
        },

        stopHotkeyCapture() {
            if (hotkeyCaptureState) {
                window.removeEventListener('keydown', hotkeyCaptureState.handler, true);
                hotkeyCaptureState = null;
            }
        }
    };
})();

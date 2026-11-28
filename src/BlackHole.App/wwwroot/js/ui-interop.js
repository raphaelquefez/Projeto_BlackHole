window.blackHoleUi = (() => {
    let dotNetHelper = null;
    const carousels = new Map();

    function prefersReducedMotion() {
        return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    }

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
        }
    };
})();

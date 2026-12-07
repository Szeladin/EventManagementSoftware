(function () {
    'use strict';

    var SELECTOR = '[data-menu-toggle]';
    var OPEN = SELECTOR + '[aria-expanded="true"]';

    function setOpen(btn, open) {
        btn.setAttribute('aria-expanded', open ? 'true' : 'false');
    }

    document.addEventListener('click', function (e) {
        var btn = e.target.closest(SELECTOR);
        if (btn) {
            setOpen(btn, btn.getAttribute('aria-expanded') !== 'true');
            return;
        }

        document.querySelectorAll(OPEN).forEach(function (open) {
            var menu = document.getElementById(open.getAttribute('aria-controls'));
            if (!menu || !menu.contains(e.target)) {
                setOpen(open, false);
            }
        });
    });

    document.addEventListener('keydown', function (e) {
        if (e.key !== 'Escape') {
            return;
        }

        document.querySelectorAll(OPEN).forEach(function (open) {
            setOpen(open, false);
            open.focus();
        });
    });

    if (window.Blazor) {
        window.Blazor.addEventListener('enhancedload', function () {
            document.querySelectorAll(OPEN).forEach(function (open) {
                setOpen(open, false);
            });
        });
    }
})();

(function () {
    'use strict';

    var PERIOD = 30000;
    var CONNECTED_PERIOD = 120000;
    var SPREAD = 1500;
    var busy = false;
    var again = false;
    var stream = null;
    var refused = false;
    var last = Date.now();

    function swap(doc, attribute, copy) {
        document.querySelectorAll('[' + attribute + ']').forEach(function (el) {
            var fresh = doc.querySelector('[' + attribute + '="' + el.getAttribute(attribute) + '"]');
            if (fresh) {
                copy(el, fresh);
            }
        });
    }

    function refresh() {
        var marker = document.querySelector('[data-live-page]');
        if (document.hidden || !marker) {
            return;
        }

        if (busy) {
            again = true;
            return;
        }

        busy = true;
        last = Date.now();
        var url = window.location.href;
        var source = new URL(marker.getAttribute('data-live-page'), document.baseURI).href;
        fetch(source, { credentials: 'same-origin' })
            .then(function (response) { return response.ok ? response.text() : null; })
            .then(function (html) {
                if (html === null || window.location.href !== url) {
                    return;
                }

                var doc = new DOMParser().parseFromString(html, 'text/html');
                swap(doc, 'data-live', function (el, fresh) {
                    if (el.innerHTML !== fresh.innerHTML) {
                        var focused = el.contains(document.activeElement) ? document.activeElement.getAttribute('href') : null;
                        el.innerHTML = fresh.innerHTML;
                        var link = focused && Array.prototype.find.call(el.querySelectorAll('a'), function (a) {
                            return a.getAttribute('href') === focused;
                        });
                        if (link) {
                            link.focus({ preventScroll: true });
                        }
                    }
                });
                swap(doc, 'data-live-class', function (el, fresh) {
                    el.className = fresh.className;
                    if (fresh.hasAttribute('aria-label')) {
                        el.setAttribute('aria-label', fresh.getAttribute('aria-label'));
                    }
                });
            })
            .catch(function () { })
            .finally(function () {
                busy = false;
                if (again) {
                    again = false;
                    refresh();
                }
            });
    }

    function close() {
        if (stream) {
            stream.close();
            stream = null;
        }
    }

    function connect() {
        var wanted = !document.hidden && document.querySelector('[data-live-page]');
        if (!wanted || refused || !window.EventSource) {
            close();
            return;
        }

        if (stream) {
            return;
        }

        var own = new EventSource(new URL('program/na-zywo', document.baseURI).href);
        stream = own;
        own.addEventListener('open', refresh);
        own.addEventListener('places', function () {
            window.setTimeout(refresh, Math.random() * SPREAD);
        });
        own.addEventListener('error', function () {
            if (own.readyState === EventSource.CLOSED && stream === own) {
                stream = null;
                refused = true;
            }
        });
    }

    function live() {
        return stream && stream.readyState === EventSource.OPEN;
    }

    window.setInterval(function () {
        if (Date.now() - last >= (live() ? CONNECTED_PERIOD : PERIOD)) {
            refresh();
        }
    }, PERIOD);
    document.addEventListener('visibilitychange', function () {
        connect();
        refresh();
    });
    if (window.Blazor) {
        window.Blazor.addEventListener('enhancedload', connect);
    }

    connect();
})();

(function () {
    'use strict';

    var NEAR = [20, 10, 5, 0];
    var field = null;
    var left = null;
    var sizes = window.ResizeObserver ? new ResizeObserver(place) : null;

    function counted(el) {
        return el instanceof Element && el.matches('input[maxlength], textarea[maxlength]')
            && !el.matches('[type="search"], [type="password"], [readonly], [disabled], [autocomplete="one-time-code"]') && el.maxLength > 0;
    }

    function place() {
        var box = document.getElementById('char-count');
        if (!field || !box) {
            return;
        }

        if (!field.isConnected) {
            hide();
            return;
        }

        var rect = field.getBoundingClientRect();
        box.style.left = (rect.right + window.scrollX - box.offsetWidth - (field.tagName === 'TEXTAREA' ? 18 : 6)) + 'px';
        box.style.top = (rect.bottom + window.scrollY - box.offsetHeight - 3) + 'px';
    }

    function count(announce) {
        var box = document.getElementById('char-count');
        if (!box || !field) {
            return;
        }

        var max = field.maxLength;
        var length = field.value.length;
        box.textContent = length + ' / ' + max;
        box.classList.toggle('char-count--full', length >= max);
        box.hidden = false;
        place();

        var before = left;
        left = Math.max(0, max - length);
        var status = document.getElementById('char-count-status');
        var crossed = announce && NEAR.some(function (limit) { return left <= limit && before > limit; });
        if (status && crossed) {
            status.textContent = status.getAttribute('data-text').replace('{0}', left);
        }
    }

    function hide() {
        var box = document.getElementById('char-count');
        var status = document.getElementById('char-count-status');
        if (sizes) {
            sizes.disconnect();
        }

        field = null;
        left = null;
        if (box) {
            box.hidden = true;
        }

        if (status) {
            status.textContent = '';
        }
    }

    function show(el) {
        hide();
        if (!counted(el)) {
            return;
        }

        field = el;
        if (sizes) {
            sizes.observe(field);
            sizes.observe(document.body);
        }

        count(false);
    }

    document.addEventListener('focusin', function (e) { show(e.target); });
    document.addEventListener('focusout', hide);
    document.addEventListener('input', function (e) {
        if (e.target === field) {
            count(true);
        }
    });
    document.addEventListener('scroll', place, true);
    window.addEventListener('resize', place);
    if (window.Blazor) {
        window.Blazor.addEventListener('enhancedload', function () { show(document.activeElement); });
    }

    show(document.activeElement);
})();

(function () {
    'use strict';

    var KEY = 'ubb-panel-menu';

    function closed() {
        try {
            var value = JSON.parse(window.localStorage.getItem(KEY));
            return Array.isArray(value) ? value : [];
        } catch {
            return [];
        }
    }

    function remember(key, open) {
        var keys = closed().filter(function (k) { return k !== key; });
        try {
            window.localStorage.setItem(KEY, JSON.stringify(open ? keys : keys.concat(key)));
        } catch {
            return;
        }
    }

    function apply() {
        var keys = closed();
        document.querySelectorAll('[data-panel-group]').forEach(function (group) {
            group.open = keys.indexOf(group.getAttribute('data-panel-group')) < 0 || !!group.querySelector('a.active');
        });
    }

    document.addEventListener('click', function (e) {
        var group = e.target.closest('summary') && e.target.closest('[data-panel-group]');
        if (group) {
            window.setTimeout(function () { remember(group.getAttribute('data-panel-group'), group.open); }, 0);
        }
    });

    if (window.Blazor) {
        window.Blazor.addEventListener('enhancedload', apply);
    }

    apply();
})();

document.addEventListener('click', function (e) {
    var link = e.target.closest('[data-focus]');
    var target = link && document.getElementById(link.getAttribute('data-focus'));
    if (target) {
        target.focus({ preventScroll: true });
        target.scrollIntoView({ block: 'center' });
    }
});

document.addEventListener('click', function (e) {
    var link = e.target.closest('.skip-link');
    var main = link && document.getElementById('main-content');
    if (main) {
        e.preventDefault();
        e.stopPropagation();
        main.focus();
    }
}, true);

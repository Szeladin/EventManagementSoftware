(function () {
    'use strict';

    var SELECTOR = 'div.ubb-recaptcha[data-sitekey]';

    function renderWidgets() {
        if (!window.grecaptcha || typeof window.grecaptcha.render !== 'function') {
            return;
        }

        document.querySelectorAll(SELECTOR).forEach(function (el) {
            if (el.querySelector('iframe')) {
                return;
            }

            var fresh = el.cloneNode(false);
            el.replaceWith(fresh);
            window.grecaptcha.render(fresh, { sitekey: fresh.getAttribute('data-sitekey') });
        });
    }

    function ensureRecaptcha() {
        if (!document.querySelector(SELECTOR)) {
            return;
        }

        if (window.grecaptcha && typeof window.grecaptcha.render === 'function') {
            renderWidgets();
            return;
        }

        if (document.getElementById('recaptcha-api')) {
            return;
        }

        var lang = document.documentElement.getAttribute('lang') || 'pl';
        var script = document.createElement('script');
        script.id = 'recaptcha-api';
        script.src = 'https://www.google.com/recaptcha/api.js?onload=ubbRecaptchaReady&render=explicit&hl=' + encodeURIComponent(lang);
        script.async = true;
        script.defer = true;
        document.head.appendChild(script);
    }

    window.ubbRecaptchaReady = renderWidgets;

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', ensureRecaptcha);
    } else {
        ensureRecaptcha();
    }

    if (window.Blazor && typeof window.Blazor.addEventListener === 'function') {
        window.Blazor.addEventListener('enhancedload', ensureRecaptcha);
    }
})();
(function () {
    'use strict';

    var SELECTOR = '[data-qr-url]';
    var LIB = 'lib/qrcode-generator/qrcode.js';

    function draw() {
        document.querySelectorAll(SELECTOR).forEach(function (el) {
            if (el.querySelector('svg')) {
                return;
            }

            var qr = window.qrcode(0, 'M');
            qr.addData(el.getAttribute('data-qr-url'));
            qr.make();
            el.innerHTML = qr.createSvgTag({ cellSize: 4, margin: 4, scalable: true });
        });
    }

    function ensure() {
        if (!document.querySelector(SELECTOR)) {
            return;
        }

        if (typeof window.qrcode === 'function') {
            draw();
            return;
        }

        if (document.getElementById('qrcode-lib')) {
            return;
        }

        var script = document.createElement('script');
        script.id = 'qrcode-lib';
        script.src = LIB;
        script.onload = draw;
        document.head.appendChild(script);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', ensure);
    } else {
        ensure();
    }

    if (window.Blazor && typeof window.Blazor.addEventListener === 'function') {
        window.Blazor.addEventListener('enhancedload', ensure);
    }
})();
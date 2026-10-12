(function () {
    var desktop = window.matchMedia('(min-width: 992px)');

    function setOpen(open) {
        document.body.classList.toggle('sidebar-open', open);
        document.querySelectorAll('[data-sidebar-toggle]').forEach(function (btn) {
            btn.setAttribute('aria-expanded', open ? 'true' : 'false');
        });
    }

    document.addEventListener('click', function (e) {
        if (e.target.closest('[data-sidebar-toggle]')) {
            setOpen(!document.body.classList.contains('sidebar-open'));
            return;
        }
        if (e.target.closest('[data-sidebar-close]')) {
            setOpen(false);
            return;
        }
        if (!desktop.matches && e.target.closest('[data-sidebar] a')) {
            setOpen(false);
        }
    });

    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') setOpen(false);
    });

    var onChange = function (e) { if (e.matches) setOpen(false); };
    if (desktop.addEventListener) desktop.addEventListener('change', onChange);
    else if (desktop.addListener) desktop.addListener(onChange);
})();

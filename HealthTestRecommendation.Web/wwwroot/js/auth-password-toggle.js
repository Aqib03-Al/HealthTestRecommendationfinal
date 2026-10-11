(function () {
    document.querySelectorAll("[data-password-toggle]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var wrap = btn.closest(".auth-password-wrap");
            if (!wrap) return;
            var input = wrap.querySelector(".auth-password-input, input");
            var icon = btn.querySelector("[data-icon]");
            if (!input) return;

            var show = input.type === "password";
            input.type = show ? "text" : "password";
            if (icon) icon.textContent = show ? "visibility_off" : "visibility";
            btn.setAttribute("aria-label", show ? "Hide password" : "Show password");
            btn.setAttribute("title", show ? "Hide password" : "Show password");
        });
    });
})();

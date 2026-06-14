window.flowTogglePwd = function (btn) {
    var input = btn.previousElementSibling;
    var reveal = input.type === 'password';
    input.type = reveal ? 'text' : 'password';
    btn.setAttribute('aria-label', reveal ? 'Hide password' : 'Show password');
    btn.classList.toggle('pwd-revealed', reveal);
};

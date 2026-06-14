// Password reveal toggle. Delegated on document so it survives Blazor
// InteractiveServer re-renders and works under CSP `script-src 'self'`
// (inline on* handlers are blocked, so the markup cannot call this directly).
document.addEventListener('click', function (e) {
    var btn = e.target.closest('.field-toggle-btn');
    if (btn === null)
        return;

    var id = btn.getAttribute('aria-controls');
    var input = id ? document.getElementById(id) : btn.previousElementSibling;
    if (input === null)
        return;

    var reveal = input.type === 'password';
    input.type = reveal ? 'text' : 'password';
    btn.setAttribute('aria-label', reveal ? 'Hide password' : 'Show password');
    btn.classList.toggle('pwd-revealed', reveal);
});

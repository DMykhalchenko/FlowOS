# Moved

This canon moved to [`docs/ui/pages/me/close/[OccurrenceId]/spec.md`](../close/%5BOccurrenceId%5D/spec.md).

The live route moved too: `/me/reflection/{OccurrenceId}` **redirects** to
`/me/close/{OccurrenceId}` (`ReflectionRedirectPage.razor`, owner ruling B, Danylo 2026-07-21) — the
surface confirms presence and moves trust, not a reflection alone, so the canonical name is the
closing form. This stub exists only so a bookmarked pre-move doc path is not silently dropped
(#4633); `flowos canon /me/close/{id}` resolves to the current spec directly.

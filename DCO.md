# Developer Certificate of Origin — and how it fits FlowOS's open-core plan

**English** · [Українська](DCO.uk.md) — the English text governs, and the certificate itself is the
Developer Certificate of Origin 1.1 as published, in English only; the Ukrainian page explains it.

## Why this exists

Epic [#1080](https://github.com/DMykhalchenko/FlowOS/issues/1080) commits FlowOS to a
**constitutional CLA (variant В)** before the project can accept external contributions at
scale: rights are collected from contributors, but bound so they can only ever be used within
[the constitution](docs/product/product-constitution.md) and transferred only to the future
community civic organisation — never sold, never used to make the kernel proprietary
(Article II.5). That CLA is lawyer-drafted and is not ready yet.

The **DCO (Developer Certificate of Origin)** below is the bridge. It is a standard,
no-drafting-required sign-off — the same mechanism used by the Linux kernel and many other
open-source projects — that lets external contributions start now instead of waiting on the
lawyer. It is deliberately lighter than the constitutional CLA: a DCO sign-off certifies that
you have the right to contribute your code under the project's license (Apache 2.0 for the
kernel); it does **not** collect the transferable rights the constitutional CLA exists to
secure (`docs/product/licensing-and-monetization.md` §17 says this explicitly: *"DCO ... does
NOT collect rights, so the governance transfer remains impossible"*).

**What this means in practice, today:** every kernel contribution is, and remains, Apache 2.0 —
open forever, per constitution Article II.5, regardless of which instrument covers it. What the
DCO does *not* yet secure is the collective right to transfer governance of those contributions
to the civic organisation once it is registered.

**What happens to DCO-signed contributions when the civic organisation is registered:** this is
recorded as an operational plan, not a legal conclusion — see DEC-104 in
[`docs/domain/decision-log.md`](docs/domain/decision-log.md). The choice between adopting the
constitutional CLA now (naming a future entity) versus continuing the DCO bridge until
registration is explicitly a **lawyer call**, tracked in Epic #1080, and this document does not
make that choice.

## How to sign off

Add a `Signed-off-by` trailer to every commit, using your real name and a working email
address:

```
git commit -s
```

This appends a line like:

```
Signed-off-by: Jane Doe <jane@example.com>
```

An unsigned commit is rejected by the DCO check described in
[`CONTRIBUTING.md`](CONTRIBUTING.md).

## The certification text

By making a contribution to this project, you certify the following (Developer Certificate of
Origin, Version 1.1 — reproduced verbatim per its own terms):

```
Developer Certificate of Origin
Version 1.1

Copyright (C) 2004, 2006 The Linux Foundation and its contributors.
1 Letterman Drive
Suite D4700
San Francisco, CA, 94129

Everyone is permitted to copy and distribute verbatim copies of this
license document, but changing it is not allowed.


Developer's Certificate of Origin 1.1

By making a contribution to this project, I certify that:

(a) The contribution was created in whole or in part by me and I
    have the right to submit it under the open source license
    indicated in the file; or

(b) The contribution is based upon previous work that, to the best
    of my knowledge, is covered under an appropriate open source
    license and I have the right under that license to submit that
    work with modifications, whether created in whole or in part
    by me, under the same open source license (unless I am
    permitted to submit under a different license), as indicated
    in the file; or

(c) The contribution was provided directly to me by some other
    person who certified (a), (b) or (c) and I have not modified
    it.

(d) I understand and agree that this project and the contribution
    are public and that a record of the contribution (including all
    personal information I submit with it, including my sign-off) is
    maintained indefinitely and may be redistributed consistent with
    this project or the open source license(s) involved.
```

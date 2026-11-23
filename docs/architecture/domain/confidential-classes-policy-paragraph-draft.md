# Confidential Classes — draft paragraph for the privacy policy (for the lawyer)

Trace IDs: TRC-PRIVACY-CONFIDENTIAL-001, DEC-354, D52-X10 (Q7), D52-X10b, INV-PRIV-003
Status: **DRAFT FOR LEGAL REVIEW — NOT IN THE LIVE POLICY.** Owner's ruling D52-X10 Q7 (2026-11-23): the paragraph goes through the lawyer, and without it `Release.Scheduling.ConfidentialClass` stays off in production. Nothing below is a legal classification of the data (health, war experience, displacement) under the Law of Ukraine on personal data protection or GDPR: that is the question put to the lawyer, in the list at the end.

## What the product does (facts, read from the code as of #7673 layer 9)

A **confidential class** is a class whose list of participants reveals something about a person's health, war experience or situation. A class is confidential when (a) its discipline is one of psychological support or recovery after injury, or (b) its leader declared one of the audiences «Ветерани», «Родини військових», «ВПО» or «Вагітні», or (c) the leader switched it on for that class. The first two cannot be switched off by the leader; the third cannot be switched off once anyone has booked.

For such a class:

- **Names.** Only the leader sees the names of those booked, and may write to them. The space that hosts the class and the owner of the hall see only a number, from three registered (below that, «менше 3»). The platform operator does not open a class roster.
- **No client record.** Booking does not create a client record of the space: the booking belongs to the person's own account and is counted for the space, never listed.
- **Public pages.** `/s`, the booking page, the widget and the catalogue show one bit, «Є місця» or «Запис закрито», and no count. The page title, link preview and structured data of the booking page name neither the class nor the space.
- **Messages.** A confirmation, reminder, cancellation, change or move sent to a participant names no class, no place and no person in its subject or text; the detail is behind the sign-in. The space gets no message per booking.
- **Your own data.** The person's export contains their own bookings, attendance and the profile they keep as a student (declared disciplines, city, what they let teachers and spaces see), and never a list of other participants. Deleting the account erases that profile, and the person stays in the count of a class and never as a row.
- **Logs.** No log line pairs a person with a confidential class; the technical log of events may still hold the name and declared disciplines carried by profile events (open item #11289).

## What the current policy says, and does not

The policy states that the studio decides what is in its client record, and does not say that (1) attendance can reveal health or war experience, (2) for these classes the leader, not the studio, holds the list of participants, or (3) the platform keeps a count for the space without names. It also describes export as a manual step, which should be re-checked against the automated assembly.

## Questions for the lawyer

1. Is attendance of such a class special-category data (health; political or philosophical beliefs, if any) under the Law of Ukraine and under GDPR, and on what basis may the platform process it?
2. Who is the controller of the leader's roster: the leader, the space, or the platform together with them, and what must each be told?
3. Is a count shown to the space from three registered acceptable, or is a higher minimum needed for small communities?
4. What wording replaces «the studio decides what is in its record» for a class whose roster the studio never holds?
5. What retention applies to the technical log (#11289) and to the notification rows of these classes?
6. Does declaring an audience («Ветерани», «ВПО», «Вагітні», «Родини військових») on a public profile need the person's explicit consent in its own right?

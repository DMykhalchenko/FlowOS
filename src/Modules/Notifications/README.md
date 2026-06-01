# Notifications Module

First domain baseline implemented for issue #26:
- tenant-owned `NotificationRequest` aggregate
- request/sent/failed event chain
- retry-safe attempt processing with idempotent attempt keys
- unit and integration tests (including tenant isolation checks)

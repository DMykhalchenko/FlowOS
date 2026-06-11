# Bug Reporting Baseline

Trace ID: TRC-PROC-BUG-001

## Purpose

Define a consistent system for reporting, triaging, and resolving defects.

## Core Requirement

FlowOS must maintain a structured bug reporting workflow from early stages.

## Required Bug Report Fields

- title
- environment (dev/stage/prod)
- module/feature area
- tenant context (if applicable)
- reproducible steps
- expected behavior
- actual behavior
- severity
- attachments (screenshots/video/logs)
- trace/correlation id (if available)

## Severity Levels

- `S1` critical: production outage, data loss risk, payment/auth failure
- `S2` high: major feature broken, no acceptable workaround
- `S3` medium: partial degradation, workaround exists
- `S4` low: minor issue, cosmetic/edge case

## Triage Rules

- every new bug must be triaged and assigned severity
- tenant-isolation, payment, and authentication bugs are priority-first
- duplicate bugs should be linked, not split into parallel tickets
- each accepted bug should have owner and target fix version/sprint

## Verification and Closure

- bug is closed only after reproduction is no longer possible
- add or update tests for regression-sensitive defects
- document root cause and prevention note for S1/S2 incidents


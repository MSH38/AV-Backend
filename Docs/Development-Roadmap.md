# Technite AV System — Development Roadmap

**Revision:** 2026-12-20 | **Status:** release priority, not implementation inventory

Release priority does not remove existing Phase 2/3 code. See [Implementation Status](Implementation-Status.md).

## Phase 1 — Operational MVP

**Must Have:** confirmed website API integration; event/talk/speaker/hall relationships; presentation upload and immutable versioning; explicit default selection; server-side validation/antivirus workflow; USB import through AV Laptop; local SQLite package; online and LAN synchronization; canonical folders; manual PowerPoint operation; essential Media Server timer; basic authentication/device security; operational logs; minimum backup/recovery.

**Should Have:** simplified setup, transfer progress/retry, scoped readiness, and warning acknowledgement.

**Could Have:** convenience automation after the essential workflow is reliable.

**Won't Have for initial release:** website-issued remote operational commands, automatic OBS production control, custom PowerPoint viewer, and unapproved advanced automation.

## Phase 2 — Operational Monitoring

Overview dashboard, Live Control Board, OBS read-only monitoring, device health, agenda reconciliation, advanced readiness, recovery packages, synchronization monitoring, and speaker graphics improvements.

## Phase 3 — Advanced Control

Custom roles/permissions, remote viewing/input (subject to security and hardware acceptance), advanced PowerPoint automation, advanced remote assistance, and centralized device administration.

## Gates

Phase 1 cannot be accepted until real API contracts, talk/hall mapping, file scanning, LAN transfer, offline/recovery policies, and measurable acceptance thresholds are approved and tested. No dependency upgrade or production migration is implied by this roadmap.

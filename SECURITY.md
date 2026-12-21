# Security Policy

## Supported versions

Only the `main` branch is supported. The application is deployed from `main`; older commits and forks receive no fixes.

## Reporting a vulnerability

**Do not open a public issue for a security problem.**

Send a private report to **alaa5366@hotmail.com** with:

- a short description and the affected page, endpoint or component;
- steps to reproduce (request, payload, account role needed);
- impact you believe it has;
- an optional proof of concept.

You can expect an acknowledgement within **5 business days** and a status update after triage. Please give a reasonable time to release a fix before publishing details.

Good-faith research that does not access other people's data, disrupt the service, or run destructive tests is welcome and will not be pursued.

## Scope

In scope: this repository and its deployed web/mobile API surface (authentication, authorization, tenant isolation, injection, XSS, CSRF, file upload, QR/token handling, data exposure).

Out of scope: findings that require a compromised device or credentials, social engineering, denial of service through extreme traffic, and reports about third-party services (Cloudinary, WhatsApp, GitHub).

## Security measures in place

The design decisions are recorded in [docs/articles/security.md](../docs/articles/security.md): cookie authentication with database revalidation, mandatory administrator MFA, scoped authorization, tenant boundaries, nonce-based CSP, anti-forgery validation, rate limiting, encrypted backups and data protection keys, and hashed credentials.

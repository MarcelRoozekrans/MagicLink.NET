# MagicLink.NET: confirm sign-in with a link or a code

Status: agreed (2026-11-20)

## Goal

A person confirms a sign-in by pressing a button on a page the email links to, or by typing a short code where the sign-in started.

## Context

* Decision: [ADR-011](../adr/0011-confirm-magic-link-sign-in-with-a-button-or-a-short-code.md).
* The provider that issues the tokens is in [run an OIDC provider for applications and CLIs](magiclink-net-run-an-oidc-provider-for-applications-and-clis.md).

## Scope

**In**

* A link in the email that opens a page with a sign-in button.
* A short code that can be typed where sign-in started.
* The same answer for a known and an unknown email address.
* A limit on how many sign-in emails one address gets.
* A limit on how many sign-ins one client IP address starts.
* A minimum time to answer a sign-in start, so the time does not tell which addresses exist.

**Out**

* Passwords, passkeys, social sign-in, and sign-in through messaging apps.

## Acceptance criteria

1. Opening the link in the email never signs anyone in; only pressing the button on the page does.
2. Typing the code where sign-in started signs the person in, also when the email was read on another device.
3. Link and code belong to one sign-in request and stop working once either is used. A code is valid for 10 minutes and allows 5 attempts.
4. An email address the source does not know gets no session and no email. The person sees the same message as for a known address ("if this address is known, you will receive an email"), so nobody can find out which addresses exist. MagicLink.NET logs the refusal for the operator.
5. A sign-in request is bound to the browser that started it: confirming in that browser completes the sign-in there.
6. Opening the link on another device or in another browser never signs anyone in; the page tells the person to type the code where sign-in started ([ADR-249](../adr/0249-confirm-the-sign-in-link-only-in-the-browser-that-started-the-sign-in.md)).
7. One address gets at most 5 sign-in emails in a sliding 15 minutes, so nobody can flood a person's mailbox by starting sign-ins for their address. Beyond that the person sees the same answer, but no email goes out, and MagicLink.NET logs it. The limit is counted in memory, per process. Added on 2026-11-21, issue #39.
8. One client IP address starts at most 20 sign-ins in a sliding 15 minutes, whatever addresses they are for, so nobody can mail or probe many addresses from one machine. Every sign-in started counts, for a known or an unknown address. Beyond that the person sees the same answer, but no email goes out, and MagicLink.NET logs it. The limit is set by `MaxSignInsPerClient` and `ClientLimitWindow` in `MagicLinkOptions` and counted in memory, per process. An IPv6 address counts per /64 network, since one machine usually holds a whole /64; an IPv4-mapped IPv6 address, as a dual-stack socket reports an IPv4 client, counts as its own IPv4 address. The client IP address is the connection's remote address; behind a reverse proxy, the host applies forwarded headers from proxies it trusts, and the container reads those proxies from `MagicLink__ForwardedHeaders__KnownProxies` and `MagicLink__ForwardedHeaders__KnownNetworks`. Added on 2026-11-22, issue #55.
9. Starting a sign-in takes at least `MinimumAnswerTime` in `MagicLinkOptions`, 500 ms by default, for every address, known or not and limited or not, so the time to answer does not tell which addresses exist while the source of who may sign in answers within it. An answer that takes longer than that is logged for the operator, with the request but not the address. A client over the limit of criterion 8 is not looked up in the source: it gets the same answer without the lookup, so the limit also caps how many addresses one machine can time. The wait does not shorten the code of criterion 3: link, code and binding cookie last `CodeLifetime` from when the answer is planned to go out, which is the later of the end of the minimum answer time and the moment MagicLink.NET starts storing the request. The answer goes out once the request is stored, so a store that answers slowly shortens the code by at most how far storing ran past the minimum answer time, and that answer is logged as slower than the minimum. No lifetime written before the answer can count from the answer itself (Marcel, 2026-12-05, issue #88). `MinimumAnswerTime` is at least 0, which turns it off, at most 10 seconds and shorter than `CodeLifetime`; the container reads it from `MagicLink__MinimumAnswerTime`. Added on 2026-12-03.

## Open questions

None yet.

## Tasks

* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/4
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/5
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/39
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/55

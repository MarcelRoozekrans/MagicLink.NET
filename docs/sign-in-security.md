---
id: sign-in-security
title: Sign-in security
sidebar_position: 6
description: Why opening the sign-in link never signs anyone in, how the button and the code work, the per-address and per-client limits, the code's lifetime and attempts, and the same answer, in the same time, for unknown addresses.
---

# Sign-in security

An email sign-in is only as safe as the link and the code in it. This page explains what MagicLink.NET does to keep
them from signing in the wrong person, and the settings that go with it.

## Opening the link never signs anyone in

Email clients and security scanners often open the links in an email before the person does. If opening the link
signed the person in, a scanner would use it up, or the wrong party would be signed in. So the link opens a page, and
opening it changes nothing.

The real protection is that the sign-in request is bound to the browser that started it. The page shows the sign-in
button only in that browser, and pressing the button signs in only there. A scanner, or anyone else who opens the
link elsewhere, gets a page that tells them to type the code where the sign-in started, and cannot sign in with the
link.

## The button or the code

A sign-in request is bound to the browser that started it, by a cookie. The person confirms it in one of two ways:

* **The button**, on the page the link opens, in the browser that started the sign-in.
* **The code**, typed in the browser that started the sign-in. This works also when the email was read on another
  device, such as a phone.

Opened on another device or in another browser, the link never signs anyone in. The page says so, and tells the person
to type the code where the sign-in started. This closes an attack where someone starts a sign-in with another person's
address in their own browser and hopes that person presses the button: a button pressed in the victim's browser does
nothing for the attacker's.

Link and code belong to one sign-in request, and both stop working once either is used. The code has 8 characters,
shown in two groups such as `ABCD-EFGH`, from letters and digits that are hard to mistake for each other.

## Code lifetime and attempts

| Setting | Container variable | Default | What it sets |
| --- | --- | --- | --- |
| `CodeLifetime` | `MagicLink__CodeLifetime` | `00:10:00` | How long the link and the code work, from when the sign-in page answers. Must be longer than `MinimumAnswerTime`. |
| `MaxCodeAttempts` | `MagicLink__MaxCodeAttempts` | `5` | How many times a code may be tried before the sign-in request stops working. |

Attempts are counted exactly, also when guesses arrive at the same time.

## The same answer for unknown addresses

An address the source of who may sign in does not know gets no email and no session. The person sees the same answer
as for a known address and the same code page, so the answer itself does not tell which addresses exist. MagicLink.NET
logs the refusal for the operator, without the address.

### The same time to answer

The work behind the answer differs per address: the source of who may sign in may take longer for an address it knows,
and a known address gets a sign-in request with an email. The email goes out in the background, so the mail server
does not slow the answer, but the rest would still show in the time to answer. So MagicLink.NET answers a typed
address only once a minimum answer time has passed, for every address: known or not, and over a limit or not.

| Setting | Container variable | Default | What it sets |
| --- | --- | --- | --- |
| `MinimumAnswerTime` | `MagicLink__MinimumAnswerTime` | `00:00:00.500` | The least time the sign-in page takes to answer a typed address. `00:00:00` turns it off; at most `00:00:10`, and shorter than `CodeLifetime`. |

<!-- snippet: SignInSecurity_MinimumAnswerTime -->
```cs
builder.Services.Configure<MagicLinkOptions>(options => options.MinimumAnswerTime = TimeSpan.FromMilliseconds(500));
```
<!-- endSnippet -->

* The wait runs alongside the work, so the answer takes as long as the slower of the two, not their sum.
* It hides only work that fits within it. A sign-in start that takes longer is answered when its work is done, and
  MagicLink.NET logs a warning with the request id and the time the work took, never the address. Such a warning means
  the source's look-up can show in the time to answer: make it faster, or raise `MinimumAnswerTime` above the time it
  usually takes.
* The code and the link last `CodeLifetime` from when the answer goes out, not from when the work started, so the
  wait takes nothing off the time the person has.
* A client over its limit, see below, is not looked up in the source at all, so the limit also caps how many addresses
  one machine can time.
* A form that fails its antiforgery check, or an address that is not an email address, is answered at once: that answer
  does not depend on who may sign in.

## Per-address and per-client limits

Two limits keep MagicLink.NET from being used to flood mailboxes or probe addresses. Beyond either one the person sees
the same answer as always, but no email goes out, and MagicLink.NET logs it.

The per-address limit counts every email to the address, from the sign-in page and from the CIBA backchannel endpoint
alike, so a person's mailbox has one budget. A client allowed to use CIBA can therefore use up an address's emails for
the window, and a sign-in started after that sends none, just as when someone types the address on the sign-in page
more often than the limit. The backchannel endpoint refuses a request beyond the limit with `access_denied`.

| Setting | Container variable | Default | What it limits |
| --- | --- | --- | --- |
| `MaxEmailsPerAddress` | `MagicLink__MaxEmailsPerAddress` | `5` | Emails one address gets within the window: sign-in emails and CIBA approval emails together. |
| `EmailLimitWindow` | `MagicLink__EmailLimitWindow` | `00:15:00` | The sliding window for the per-address limit. |
| `MaxSignInsPerClient` | `MagicLink__MaxSignInsPerClient` | `20` | On the sign-in page, the sign-ins one client IP address starts within the window, for any addresses, known or not; at the CIBA backchannel endpoint, the requests one client id makes within it. |
| `ClientLimitWindow` | `MagicLink__ClientLimitWindow` | `00:15:00` | The sliding window for the per-client limit: per client IP address on the sign-in page, per client id at the backchannel endpoint. |

In an app, set them in `MagicLinkOptions`:

<!-- snippet: SignInSecurity_Limits -->
```cs
builder.Services.Configure<MagicLinkOptions>(options =>
{
    options.MaxEmailsPerAddress = 5;
    options.EmailLimitWindow = TimeSpan.FromMinutes(15);
    options.MaxSignInsPerClient = 20;
    options.ClientLimitWindow = TimeSpan.FromMinutes(15);
});
```
<!-- endSnippet -->

* The per-address limit counts every email that went into the queue, also one whose sending later fails. A sign-in
  that gets no email, for an unknown address or over a limit, does not count against the address.
* The per-client limit counts every sign-in started, for a known or an unknown address. An IPv6 address counts by its
  /64 network, since one machine usually holds a whole /64. An IPv4 address that a dual-stack socket reports as an
  IPv4-mapped IPv6 address counts as itself.
* Both limits are counted in memory, per process. With several processes behind a load balancer, each one allows that
  many.

Every setting must be positive; MagicLink.NET does not start otherwise. A client over its limit is not looked up in
the source of who may sign in.

### The client's address behind a proxy

The per-client limit counts the connection's remote address. Behind a reverse proxy that is the proxy's address, so
every person would count against the same limit. Trust the proxy's forwarded headers: in an app with ASP.NET Core's
`UseForwardedHeaders`, and in the container with `MagicLink__ForwardedHeaders__KnownProxies__0` or
`MagicLink__ForwardedHeaders__KnownNetworks__0`. See
[HTTPS and forwarded headers](container-image.md#https-and-forwarded-headers).

## What the store keeps

The store keeps no secret in a usable form. The link token is stored as a SHA-256 hash. The cookie that binds the
request to the browser holds a secret; the store keeps its hash, and the code only as an HMAC keyed with that secret.
A copy of the database alone does not reveal the code or allow guessing it.

## Further reading

* [ADR-011: Confirm magic-link sign-in with a button or a short code](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/adr/0011-confirm-magic-link-sign-in-with-a-button-or-a-short-code.md)
* [ADR-249: Confirm the sign-in link only in the browser that started the sign-in](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/adr/0249-confirm-the-sign-in-link-only-in-the-browser-that-started-the-sign-in.md)
* [Spec: Confirm sign-in with a link or a code](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/specs/magiclink-net-confirm-sign-in-with-a-link-or-a-code.md)

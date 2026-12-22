# MagicLink.NET: see and decide open approval requests

Status: agreed (2026-12-13)

## Goal

A signed-in person sees their open approval requests in MagicLink.NET and approves or denies them in one place.

## Context

* Depends on [Approve an action through CIBA](magiclink-net-approve-an-action-through-ciba.md), which creates the requests and the email page.

## Scope

**In**

* A page in MagicLink.NET that lists the open approval requests of the signed-in person: the asking client, the action (`binding_message`) and the time left, with **Approve** and **Deny** per request.
* The person reaches it through the ordinary magic-link sign-in of MagicLink.NET.

**Out**

* Decided or expired requests, a history.
* Notifications other than the email of the CIBA Spec.
* Approving through another app.

## Acceptance criteria

1. A signed-in person who opens the page sees only their own open requests, each with the client's name, the action and the time left.
2. **Approve** or **Deny** on the page has the same effect as on the email page. The request then leaves the list, and its email link no longer works.
3. A person without a session is sent through the magic-link sign-in first, and comes back to the page.
4. An expired or decided request is not listed.
5. The page's buttons are protected against cross-site requests, as the sign-in pages are.

## Open questions

* *Does the page also show recently decided requests, for example of the last day?* No: decided requests are not shown, there is no history.

## Tasks

Milestone "Action approval": https://github.com/MarcelRoozekrans/MagicLink.NET/milestone/5

* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/149

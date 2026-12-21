---
id: sign-in-email
title: The sign-in email
sidebar_position: 5
description: Send the sign-in email over SMTP with StartTls, ImplicitTls or None, or replace the sender with your own ISignInMessageSender; sending happens in the background with retries.
---

# The sign-in email

The sign-in email holds a link and a short code. MagicLink.NET sends it over SMTP by default, or through a sender you
register instead.

## SMTP, the default

Set the SMTP server in `MagicLinkSmtpOptions`:

<!-- snippet: SignInEmail_Smtp -->
```cs
builder.Services.Configure<MagicLinkSmtpOptions>(smtp =>
{
    smtp.Host = "smtp.example.com";
    smtp.Port = 587;
    smtp.Security = MagicLinkSmtpSecurity.StartTls;
    smtp.UserName = "signin@example.com";
    smtp.Password = smtpPassword;
    smtp.From = "Sign-in <signin@example.com>";
});
```
<!-- endSnippet -->

In the container image the same settings are `MagicLink__Smtp__Host`, `MagicLink__Smtp__Port` and so on.

| Setting | Default | What it sets |
| --- | --- | --- |
| `Host` | none, required | The SMTP server's host name. |
| `Port` | `587` | The SMTP server's port, the submission port by default. |
| `Security` | `StartTls` | How the connection is protected; see below. |
| `UserName` | none | The user name to sign in to the server with. Without it the email is sent without signing in. |
| `Password` | none | The password that goes with `UserName`. |
| `From` | none, required | The sender, an address with an optional name, such as `Sign-in <signin@example.com>`. |
| `Subject` | `Your sign-in link and code` | The subject of the email. |

The settings are needed only while SMTP is the sender. MagicLink.NET then does not start without `Host` and a valid
`From`, with a port outside 1 to 65535, or with an empty subject.

### Security

`Security` sets how the sender protects its connection to the mail server:

* **`StartTls`**, the default: connect without TLS, then upgrade with STARTTLS before anything is sent, usually on port
  587 or 25. A server that does not offer STARTTLS gets nothing: the send fails rather than going out unencrypted.
* **`ImplicitTls`**: TLS from the first byte, usually on port 465. The port does not change with this setting, so set
  `Port` to `465` as well.
* **`None`**: no TLS at all. The email holds a link and a code that sign the person in, so use this only for a mail
  server on the same host or network.

The sender never falls back to an unencrypted connection unless `Security` is `None`.

### What the email says

The email is plain text. It tells the person to open the link in the browser where they started and press the button
on the page, or to type the code there, and says until when the link and the code work.

## Your own sender

Implement `ISignInMessageSender` to send the email another way, for example through a mail service with an API, or to
keep the messages in a test:

<!-- snippet: SignInEmail_Sender -->
```cs
public sealed class MailServiceSender(MailServiceClient client) : ISignInMessageSender
{
    public async ValueTask SendAsync(SignInMessage message, CancellationToken cancellationToken)
    {
        await client.SendAsync(message.Email, message.Link, message.Code, message.ExpiresAt, cancellationToken);
    }
}
```
<!-- endSnippet -->

Register it:

<!-- snippet: SignInEmail_RegisterSender -->
```cs
builder.Services.AddSingleton<ISignInMessageSender, MailServiceSender>();
builder.Services.AddSingleton<IApprovalMessageSender, ApprovalMailServiceSender>();
```
<!-- endSnippet -->

`MailServiceClient` stands for your mail service's client. Registering a sender replaces the SMTP one, before or after
`AddMagicLink`, and the SMTP settings are then not checked.

A `SignInMessage` carries:

| Property | What it is |
| --- | --- |
| `Email` | The address the person typed, normalized. |
| `Link` | The page with the sign-in button. It works only in the browser that started the sign-in. |
| `Code` | The short code to type where the sign-in started. |
| `ExpiresAt` | When link and code stop working. |
| `RequestId` | The sign-in request the email belongs to, as the log names it. It signs nobody in. |

A sender should:

* **throw when a send fails**, so it is retried;
* **stop promptly when its token is cancelled**;
* **never log `Link` or `Code`**, and keep them out of exception messages: either one signs the person in, and
  MagicLink.NET logs the exception of a send that fails.

## Sending in the background

The sign-in page does not wait for the email. It hands the message to a queue inside the process, and a background
service sends it, four at a time. A slow or failing mail server delays no answer to the person. The answer waits for
the minimum answer time instead, the same for every address, so the time does not tell whether an email went out; see
[the same time to answer](sign-in-security.md#the-same-time-to-answer).

A failed send is retried: 3 attempts in all, 2 and then 4 seconds apart with some jitter, and at most 30 seconds per
attempt. An email still being sent after two minutes is given up. A send that still fails after its retries is logged
with its request id and the exception the sender threw, and dropped; the person can request a new email. MagicLink.NET
adds no link or code to that log entry, but it cannot remove one that a sender put in its exception message. The retry
covers your own sender too.

The queue lives in memory only. After a restart an unsent email is lost, and the person requests a new one. The queue
holds at most 1,000 waiting emails; beyond that a new email is dropped and logged.

## Further reading

* [ADR-015: Send sign-in email through a pluggable sender, SMTP by default](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/adr/0015-send-sign-in-email-through-a-pluggable-sender-smtp-by-default.md)
* [Spec: Send the sign-in email through a pluggable sender](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/specs/magiclink-net-send-the-sign-in-email-through-a-pluggable-sender.md)

## The approval email

A CIBA request (see the spec "Approve an action through CIBA") sends an approval email to the address in `login_hint`.
It names the client by its display name, or its client id when it has none, shows the `binding_message` and the expiry,
and carries a link. The link opens a page with **Approve** and **Deny** buttons; opening it decides nothing, only a POST
from a button does, and a request is decided once. The email goes through the same kind of background queue with
retries as the sign-in email, so the backchannel endpoint does not wait for SMTP. A request over the per-address email
limit or the per-client limit (`MaxSignInsPerClient`, counted per client id here) is answered with `access_denied` and
sends nothing.

The link's value is in its query string, so the web server's own request log can show it. MagicLink.NET never logs the
link or its value; a host that keeps request logs sets the log level of `Microsoft.AspNetCore.Hosting.Diagnostics` to
`Warning` or higher.

The default sender is SMTP too, with the same settings; its subject is `MagicLinkSmtpOptions.ApprovalSubject`. Implement
`IApprovalMessageSender` to send it another way:

<!-- snippet: SignInEmail_ApprovalSender -->
```cs
public sealed class ApprovalMailServiceSender(MailServiceClient client) : IApprovalMessageSender
{
    public async ValueTask SendAsync(ApprovalMessage message, CancellationToken cancellationToken)
    {
        await client.SendApprovalAsync(message.Email, message.ClientName, message.BindingMessage, message.Link, message.ExpiresAt, cancellationToken);
    }
}
```
<!-- endSnippet -->

An `ApprovalMessage` carries `Email`, `ClientName`, `BindingMessage`, `Link`, `ExpiresAt` and `RequestId`. Never log the
link. The start-up check of the SMTP settings runs while either sender is SMTP. A host that replaces the sign-in sender
but not the approval sender, and has no SMTP settings, stops at start.

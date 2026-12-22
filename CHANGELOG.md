# Changelog

## [0.2.11](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.10...v0.2.11) (2026-12-22)


### Features

* Allow CIBA per client in the container, with a flow test under Native AOT ([#190](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/190)) ([ad725dc](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/ad725dce77897fbde083afc1fa15ad44bf514057))
* List and decide open approval requests after sign-in ([#193](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/193)) ([b49bc0c](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/b49bc0c03701e01045e10c5922bf6e2055e9bee3))

## [0.2.10](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.9...v0.2.10) (2026-12-22)


### Features

* Issue tokens for an approved request through the CIBA grant ([#186](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/186)) ([01b1f0b](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/01b1f0bebe855b6f188c207203bd8c31ee8286d7))

## [0.2.9](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.8...v0.2.9) (2026-12-21)


### Features

* Email the approval request and decide it on an Approve/Deny page ([#183](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/183)) ([445d043](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/445d043dd8c0997e64e99e35973a455a5fac7c09))

## [0.2.8](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.7...v0.2.8) (2026-12-21)


### Features

* Accept CIBA requests at a backchannel authentication endpoint ([#180](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/180)) ([e085f06](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/e085f061e38ff3c4809ccd875f30af3e7fa2c756))

## [0.2.7](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.6...v0.2.7) (2026-12-19)


### Bug Fixes

* Keep the grant's audiences when a scope moves to another API ([ac64071](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/ac64071009806e2489cf73450a1dfc76d866490c)), refs [#165](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/165)

## [0.2.6](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.5...v0.2.6) (2026-12-18)


### Features

* Put an API's audience in aud on sign-in, refresh and device flow ([#158](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/158)) ([7f64412](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/7f64412a42c529ec739e60731b5825891a0cec2b))
* Register APIs from the container's configuration, with a start-up check ([#164](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/164)) ([ddd623b](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/ddd623b0d6316055954f2e29fd85c240dcc3c454)), refs [#140](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/140)
* Register APIs with an audience and scopes in code ([#156](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/156)) ([89f27a4](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/89f27a4fce2361cffe4f6520aa379cde74f8c5ab)), refs [#138](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/138)


### Bug Fixes

* Refuse only audiences that differ by one trailing slash ([#168](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/168)) ([8be7b50](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/8be7b50c7f82d00a6b678a8668e7a2ca7602f5f6))

## [0.2.5](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.4...v0.2.5) (2026-12-10)


### Bug Fixes

* **deps:** pin Microsoft.Bcl.Cryptography 10.0.16 for GHSA-jhxf-6qff-p2jg ([#128](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/128)) ([7a9db08](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/7a9db08a0e72efc38dcabd0f4527ad35ba3219bf)), closes [#127](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/127)

## [0.2.4](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.3...v0.2.4) (2026-12-03)


### Features

* add a minimum answer time to starting a sign-in ([ca72128](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/ca72128ea318ed99f9f8c936549777a4b6f3283f))


### Bug Fixes

* stop the container probing for Kerberos libraries ([1970b46](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/1970b465f2feba7a5901c20681b3ee5d690e0836))

## [0.2.3](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.2...v0.2.3) (2026-12-03)


### Features

* keep the Data Protection key ring in the PostgreSQL store ([ebfe59b](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/ebfe59bac19c7de35667d366261a28ae0055d047))

## [0.2.2](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.1...v0.2.2) (2026-12-01)


### Features

* publish the container image to GHCR on release ([77e585b](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/77e585ba1bbcdd2da515f1f4ec4b79292806c73d))

## [0.2.1](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.2.0...v0.2.1) (2026-12-01)


### Features

* add the MagicLink brand mark ([d0bd879](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/d0bd879260088d45ab1d48fa1c5f232432a92752))

## [0.2.0](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.1.2...v0.2.0) (2026-11-22)


### ⚠ BREAKING CHANGES

* send the sign-in email over port 465 too, through MailKit

### Features

* build the container image for linux-x64 and linux-arm64 ([03cbd38](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/03cbd38998a39092210da5447e8f872c1a4a5847)), closes [#53](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/53)
* limit how many sign-ins one client IP address starts ([d2bf10b](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/d2bf10b4c58a2f6e2b804c4ce125cd6fe0ec4fd8)), closes [#55](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/55)
* send the sign-in email over port 465 too, through MailKit ([3a2f0cb](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/3a2f0cbd757355b92c0c1baaac3a2d9f909bfd9e)), closes [#54](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/54)

## [0.1.2](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.1.1...v0.1.2) (2026-11-22)


### Features

* confirm sign-in on the page with a button or a code ([#31](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/31)) ([683405e](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/683405e875f40b93c9993027f073ea5dbd670194))
* decide who may sign in and with which groups through a pluggable source ([#35](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/35)) ([eb79e21](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/eb79e21577d40f9b54a16a0fadb85d4175b87bc7))
* extend a session with a refresh token instead of a new email ([d53630e](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/d53630ea6eeff79b878f3ff3b102c88c5c54027b)), closes [#10](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/10)
* give an unknown email address the same answer as a known one ([#38](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/38)) ([a307512](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/a307512fd2d1add8f59d5e2422c3f5ba886711f7)), closes [#5](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/5)
* host MagicLink.NET in an ASP.NET Core app with services.AddMagicLink ([3969c45](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/3969c455993246b7478191cc8868d7ba2567023a)), closes [#11](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/11)
* limit how many sign-in emails one address gets ([f03eb62](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/f03eb62854c32e30115d1f0246e6a5224a121c35)), closes [#39](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/39)
* read who may sign in from an existing PostgreSQL or SQL Server database ([539b58e](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/539b58e8598ba3819e066f06446ca4fa766220c1)), closes [#8](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/8)
* run MagicLink.NET on its own from a container image ([002e9c3](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/002e9c3714b03a297fa72335405b28052ccfa2cf)), closes [#11](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/11)
* send the sign-in email in the background, over SMTP by default ([#33](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/33)) ([8d4d6ac](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/8d4d6ac5efbf55879b2b0efead17863da331bd65)), closes [#6](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/6)
* show whether an address may sign in with the check-sign-in command ([6d3d218](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/6d3d21825ae15128e312369b15d56808d7280b7c)), closes [#9](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/9)
* sign a person in on a CLI through the device authorization grant ([8d665d5](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/8d665d5b4c7f7bab6ce0b7cfb5648b68060d54a7)), closes [#24](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/24)
* sign people in to OIDC applications through the browser ([4093547](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/4093547be501651fd14125f49d4f513831c22218))

## [0.1.1](https://github.com/MarcelRoozekrans/MagicLink.NET/compare/v0.1.0...v0.1.1) (2026-11-21)


### Features

* **postgresql:** prune expired tokens and authorizations every hour ([72f85db](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/72f85dbe200ac39161d9c6d5c1db3451c5ad4ead))

## 0.1.0 (2026-11-20)


### Features

* **postgresql:** own OpenIddict store on PostgreSQL ([#20](https://github.com/MarcelRoozekrans/MagicLink.NET/issues/20)) ([3568edb](https://github.com/MarcelRoozekrans/MagicLink.NET/commit/3568edb4f411aa175ece2d9f679badafa2fa83c1))

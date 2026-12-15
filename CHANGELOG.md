# Changelog

## [0.6.1](https://github.com/slaesh/audio-orchestrator/compare/v0.6.0...v0.6.1) (2026-12-15)


### Bug Fixes

* **volume:** prevent group volume increase on stream switch and fix snapserver idle_threshold ([bcc6573](https://github.com/slaesh/audio-orchestrator/commit/bcc65735267cfec2df35ca6ce2fb6f855381e9dc))

## [0.6.0](https://github.com/slaesh/audio-orchestrator/compare/v0.5.2...v0.6.0) (2026-12-07)


### Features

* **spotify:** enable AUDIO_SMOOTHING and tune Snapserver idle/dryout params ([#18](https://github.com/slaesh/audio-orchestrator/issues/18)) ([b7566e0](https://github.com/slaesh/audio-orchestrator/commit/b7566e047b145d14b52222f9c414d175166f6efd))

## [0.5.2](https://github.com/slaesh/audio-orchestrator/compare/v0.5.1...v0.5.2) (2026-11-08)


### Bug Fixes

* **broadcast:** drain client buffer before applying announcement volume ([#16](https://github.com/slaesh/audio-orchestrator/issues/16)) ([b5286d5](https://github.com/slaesh/audio-orchestrator/commit/b5286d53fd010ea188c63beb064648fb06ab5a12))

## [0.5.1](https://github.com/slaesh/audio-orchestrator/compare/v0.5.0...v0.5.1) (2026-11-07)


### Bug Fixes

* **rooms:** fallback to hostname when friendly name is not set and filter stale ghost clients ([#13](https://github.com/slaesh/audio-orchestrator/issues/13)) ([e78e051](https://github.com/slaesh/audio-orchestrator/commit/e78e051e68ca9039c536eddece266dc1b4e615ed))
* **volume:** suppress spotify volume echoes and debounce slider sync ([#12](https://github.com/slaesh/audio-orchestrator/issues/12)) ([e84e38c](https://github.com/slaesh/audio-orchestrator/commit/e84e38c2db45711da0ff64a2506193b8d605be7f))

## [0.5.0](https://github.com/slaesh/audio-orchestrator/compare/v0.4.1...v0.5.0) (2026-10-24)


### Features

* **broadcast:** add audio broadcast and announcement endpoints with group and room targeting ([#10](https://github.com/slaesh/audio-orchestrator/issues/10)) ([638f41e](https://github.com/slaesh/audio-orchestrator/commit/638f41e13c8045df5b1dcae0a8658c4f351fe5d6))
* **mqtt:** add home assistant mqtt integration with discovery and live controls ([#8](https://github.com/slaesh/audio-orchestrator/issues/8)) ([09773ad](https://github.com/slaesh/audio-orchestrator/commit/09773ad2d847a7ec3306c99f6d1522a21a402cf5))
* **system:** add health and info endpoints, remove obsolete IDEAS.md, and clean up test warnings ([#11](https://github.com/slaesh/audio-orchestrator/issues/11)) ([83a590c](https://github.com/slaesh/audio-orchestrator/commit/83a590c19fba20d7485d70f651675a72e2c9efaa))


### Bug Fixes

* **tests:** resolve expected version dynamically in SystemControllerTests ([bf122fb](https://github.com/slaesh/audio-orchestrator/commit/bf122fb785c95596a237cb4295d83c79df1c6956))

## [0.4.1](https://github.com/slaesh/audio-orchestrator/compare/v0.4.0...v0.4.1) (2026-10-22)


### Bug Fixes

* **spotify:** dynamically resolve latest compatible version for new nodes ([#7](https://github.com/slaesh/audio-orchestrator/issues/7)) ([beb90c4](https://github.com/slaesh/audio-orchestrator/commit/beb90c4852d4028c63201b1788e88ec367b6d8df))
* **types:** harden API types with StreamStatus, NodeType, UpgradePhase and fix codegen mappings ([#5](https://github.com/slaesh/audio-orchestrator/issues/5)) ([92e8bd4](https://github.com/slaesh/audio-orchestrator/commit/92e8bd4bf0b516520a0fd5e93ab508ab9b39b7c7))

## [0.4.0](https://github.com/slaesh/audio-orchestrator/compare/v0.3.0...v0.4.0) (2026-10-21)


### Features

* **volume:** selectable cubic and linear volume profiles ([#4](https://github.com/slaesh/audio-orchestrator/issues/4)) ([bf77472](https://github.com/slaesh/audio-orchestrator/commit/bf77472b2c8dab56c0d5307844745409dc6438ac))


### Bug Fixes

* **volume:** preserve room mix volume on assignment and persist individual mute states ([47a29db](https://github.com/slaesh/audio-orchestrator/commit/47a29dbe066d56933541475f762d85e8150d7722))

## [0.3.0](https://github.com/slaesh/audio-orchestrator/compare/v0.2.0...v0.3.0) (2026-10-19)


### Features

* **orchestrator:** add resilient node upgrades, container status tracking, and clean plugin dialog ([3ecef84](https://github.com/slaesh/audio-orchestrator/commit/3ecef84c53e66c9db29b99e2e170d5b07d3300f3))
* **orchestrator:** unify container update flow and render markdown release notes for spotify and radio plugins ([d2c1f49](https://github.com/slaesh/audio-orchestrator/commit/d2c1f49effa4ec93324b7c1075cd32d14df2b1f8))
* **spotify:** add container update detection and selective node upgrade ([8c14a46](https://github.com/slaesh/audio-orchestrator/commit/8c14a46a7bf5c60d34799a73c8e989ccf33a3ffb))
* **ui:** remove redundant MaxVolume badge and reduce release cache to 5m ([742d78e](https://github.com/slaesh/audio-orchestrator/commit/742d78ed186dc938586274ac509e5989bf5f373c))


### Bug Fixes

* **docker:** ensure compose builds local orchestrator image instead of pulling ([0706b5d](https://github.com/slaesh/audio-orchestrator/commit/0706b5da8f0361ace653502c053f10c18b686c7e))
* **spotify:** backfill missing CurrentVersion and add resilient fallback in UI ([8e97594](https://github.com/slaesh/audio-orchestrator/commit/8e975945e38f07e86357133bc527b6faeea626b9))
* **spotify:** safely handle inactive sessions and enforce group volume on connect ([b3b882d](https://github.com/slaesh/audio-orchestrator/commit/b3b882d17c86ee946e74d913847bf1e97024b291))

## [0.2.0](https://github.com/slaesh/audio-orchestrator/compare/v0.1.0...v0.2.0) (2026-10-18)


### Features

* initial release of audio-orchestrator v0.1.0 ([6323ced](https://github.com/slaesh/audio-orchestrator/commit/6323ced30e4fea1757d1a2d0f85f61485a6271fa))


### Performance Improvements

* prevent background services and migrations during build-time openapi generation ([e5d9342](https://github.com/slaesh/audio-orchestrator/commit/e5d9342e3b58e583f45b0161e2e096255051fa7e))

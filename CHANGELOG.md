# Changelog

## [0.5.0](https://github.com/Exhabition/emby-downloads-sync/compare/v0.4.1...v0.5.0) (2026-12-25)


### Features

* accept several source and target devices in one-way routes ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))
* add an option to keep deleted copies away ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))
* remove name prefix and suffix, which Emby ignores ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))
* show every planned download in a preview, including for unsaved routes ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))


### Bug Fixes

* copy the requested downloads instead of a "Latest" selection ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))
* limit plugin pages to administrators, because the settings page exposed the API key to every signed-in user ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))
* make dashboard route buttons work and open settings from the Plugins page ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))
* remove markup from device, user, and route names on the dashboard ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))
* return results from the preview and run API, and 404 for unknown routes ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))
* run routes on every scheduled task instead of every other one ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))
* stop creating duplicates when Emby adjusts a requested download ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))


### Performance Improvements

* plan large download lists in milliseconds ([3ffecbf](https://github.com/Exhabition/emby-downloads-sync/commit/3ffecbf61cce618083fab08b1c2ce11eca907e46))

## [0.4.1](https://github.com/Exhabition/emby-downloads-sync/compare/v0.4.0...v0.4.1) (2026-08-18)


### Bug Fixes

* route plugin settings and list commands ([013f778](https://github.com/Exhabition/emby-downloads-sync/commit/013f778cad7534119278b5f5801168384fcdac44))

## [0.4.0](https://github.com/Exhabition/emby-downloads-sync/compare/v0.3.0...v0.4.0) (2026-08-18)


### Features

* improve device settings workflow ([7ae2efd](https://github.com/Exhabition/emby-downloads-sync/commit/7ae2efdc36390afa2583f3167be3a69747d6f4ac))

## [0.3.0](https://github.com/Exhabition/emby-downloads-sync/compare/v0.2.1...v0.3.0) (2026-08-18)


### Features

* simplify settings experience ([b285aa3](https://github.com/Exhabition/emby-downloads-sync/commit/b285aa3e0343ec6708d6cb0953c60835dd27746a))

## [0.2.1](https://github.com/Exhabition/emby-downloads-sync/compare/v0.2.0...v0.2.1) (2026-08-18)


### Bug Fixes

* publish universal plugin DLL ([3e4b0bf](https://github.com/Exhabition/emby-downloads-sync/commit/3e4b0bfcfa963c8af1878325b26db5d2ff904375))
* publish universal plugin DLL ([0de5cf3](https://github.com/Exhabition/emby-downloads-sync/commit/0de5cf37fb5efa4423e355c751ee183741a93992))

## [0.2.0](https://github.com/Exhabition/emby-downloads-sync/compare/v0.1.0...v0.2.0) (2026-08-18)


### Features

* convert downloads sync into an Emby plugin ([6ea08bd](https://github.com/Exhabition/emby-downloads-sync/commit/6ea08bd765c10e25acd9ba7c1f712911b4b410e6))


### Bug Fixes

* target framework ([2a8c02c](https://github.com/Exhabition/emby-downloads-sync/commit/2a8c02c26be82140eb7cacd0000ed63176544909))

## 0.1.0

- Initial standalone download synchronization worker.

# Code Signing Policy — MăngJP

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

## Project Information
- **Project:** MăngJP — Open-source Japanese learning desktop & Android application
- **Repository:** https://github.com/minhdangfptu/MangJP
- **License:** [MIT License](LICENSE)

## Committers, Reviewers, and Approvers
All code changes are maintained, reviewed, and approved by the project maintainer:
- **Minh Đặng** (`@minhdangfptu`) — Lead Developer, Reviewer & Release Approver

## Release & Signing Process
1. All official Windows releases (`MangJP-Installer.exe`) are built strictly from source code in this repository via GitHub Actions (`.github/workflows/release.yml`).
2. Before signing, automated tests (`MangJP.Tests`) must pass on every build.
3. No proprietary components, adware, malware, or hardcoded server credentials are included in signed builds.
4. Only artifacts produced by the official GitHub Actions workflow are submitted to SignPath.io for signing under the `release-signing` policy.

## Privacy Policy
- MăngJP does not transmit personal data to any third party without user action or explicit configuration.
- Cloud database synchronization (MongoDB) and AI features (Gemini API / Pixabay API) are user/admin-configured and not hardcoded into the distributed binaries.
- For security reports or questions, please open an issue on [GitHub Issues](https://github.com/minhdangfptu/MangJP/issues).

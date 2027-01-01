# Security policy

WattLedger records data locally without a kernel driver or administrator rights. An explicit update check requests stable release metadata from the GitHub Releases API. Download and installation require a separate user action. The desktop constructs a project URL from a validated version and a fixed asset name, restricts redirects to GitHub release hosts, and verifies the byte count and SHA-256 digest before installation. The digest comes from the same GitHub release as the package. It checks integrity and does not provide an independent publisher signature.

If you find a security issue:

1. Do not open a public issue with exploit details.
2. Use GitHub's private vulnerability reporting on the repository, or contact the maintainers through the address in the repository profile.
3. Include the WattLedger version, Windows build, and a minimal reproduction.

The most relevant risk areas are native interop (SetupAPI / battery IOCTL / PDH) and parsing of local database or export data. Reports about crashes, memory-safety issues, or unexpected file/network access are welcome.

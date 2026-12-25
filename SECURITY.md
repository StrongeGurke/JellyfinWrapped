# Security Policy

Only the latest release receives fixes.

## Reporting a vulnerability

Please do not open a public issue. Open the **Security** tab of this repository and choose **Report a vulnerability**. Include the affected version, your Jellyfin version, steps to reproduce and the impact. Never include API keys.

Expect a first answer within about a week. Good faith research that uses only your own accounts and systems will not be pursued.

## Trust model

- Only Jellyfin administrators can configure the plugin.
- Users can read and change only their own data. The review of the server contains no names and respects the library access of the reader.
- Only administrators can enter the address of an AI server. Users with their own key can reach only the fixed addresses of known providers.
- Answers of an AI are untrusted: they are checked, shortened and added to the page only as text.

## Verifying releases

Releases come with `SHA256SUMS.txt` and a build provenance attestation: `gh attestation verify <file> --repo StrongeGurke/JellyfinWrapped`.

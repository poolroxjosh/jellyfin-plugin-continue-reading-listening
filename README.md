# Continue Reading & Listening

A Jellyfin plugin prototype that adds two Home Screen Sections rows:

- **Continue Reading** — books with a saved, unfinished playback position.
- **Continue Listening** — audiobooks with a saved, unfinished playback position.

It extends [Home Screen Sections](https://github.com/IAmParadox27/jellyfin-plugin-home-sections). It does not replace that plugin.

## Prototype status

This is an early prototype. It is not yet published as an installable plugin package or Jellyfin plugin repository. The GitHub Actions build is the first compatibility check against Jellyfin 12.4.

## Requirements

- Jellyfin 12.4
- Home Screen Sections installed and configured
- The plugin's configuration page can independently enable each row, set the maximum row size, and hide completed items.

## Build

The GitHub Actions workflow builds the project using .NET 10. The resulting plugin assembly is:

`Jellyfin.Plugin.ContinueReadingListening.dll`

## Notes

The rows are generated per Jellyfin user from that user's saved item playback state. An item only appears if it has a positive resume position. Empty result sets return no cards.

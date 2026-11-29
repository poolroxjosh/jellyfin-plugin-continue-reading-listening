# Continue Reading & Listening

Adds **Continue Reading** and **Continue Listening** rows through [Home Screen Sections](https://github.com/IAmParadox27/jellyfin-plugin-home-sections).

## Requirements

- Jellyfin 12.4
- Home Screen Sections installed and enabled

## Enable a row for everyone

In this plugin's configuration, enable the desired section and save. Then click **Enable Continue Reading for everyone** or **Enable Continue Listening for everyone**.

The button enables that row in Home Screen Sections and turns **User Override** off for it. Existing and future accounts will use the server-controlled row. Other sections and their saved order/layout are preserved. Users only need to reload Home; no console commands, manual cache clearing, or server restart are needed for the button's changes.

To let users hide the row again, turn **User Override** back on for it in Home Screen Sections. Existing saved personal selections then apply again.

The plugin does not enable Home Screen Sections globally. Enable it in its Global Settings first. The server-wide buttons require an administrator.

## Server defaults and personal settings

A user's saved selection can differ from the enabled rows in Home Screen Sections' administrator configuration. New users inherit the server configuration, not another account's personal list. Review the actual server section settings when accounts differ.

Some built-in sections depend on watch history, accessible libraries, or matching items. Enabling a section does not guarantee that it has cards for a new account. These resume rows require the current user's saved positive playback position and respect the option to hide completed items.

## Build and release

Build with .NET 10:

```sh
dotnet build src/ContinueReadingListening/ContinueReadingListening.csproj --configuration Release
```

The GitHub Build workflow validates compilation and creates an installable ZIP. The release workflow accepts a four-part version, builds the selected ref, uploads the release ZIP, and updates `manifest.json` from a separate checkout of current `main`. Use a new version for each published build.

The assembly is `Jellyfin.Plugin.ContinueReadingListening.dll`.

# Continue Reading & Listening

Adds two rows to your Jellyfin home screen through [Home Screen Sections](https://github.com/IAmParadox27/jellyfin-plugin-home-sections):

- **Continue Reading** — resume books with saved reading progress.
- **Continue Listening** — resume audiobooks with saved playback progress.

This plugin requires Home Screen Sections and extends its existing functionality.

> [!IMPORTANT]
> This is an early prototype targeting **Jellyfin 12.4**. Compatibility with other server versions and clients has not been verified.

## Requirements

- Jellyfin **12.4**
- [Home Screen Sections](https://github.com/IAmParadox27/jellyfin-plugin-home-sections), installed and configured with its required dependencies

## Configuration

In the plugin’s configuration page, you can:

- Enable Continue Reading and Continue Listening independently.
- Set the maximum number of items per row.
- Hide completed books and audiobooks.

Enable the corresponding rows in **Home Screen Sections → Section Settings** as well. Accounts with saved personal section selections may also need to enable the new rows individually.

Each row uses the signed-in user’s saved progress. Items must have a positive resume position to appear. Rows without matching items may remain hidden.

## Known issue: section changes do not appear

Home Screen Sections **3.0.4.0** has a server-side cache invalidation bug. Changes to user section selections or administrator section settings may not appear until Jellyfin restarts or the cached home-screen snapshot expires.

Clearing the browser cache does not clear this server-side snapshot.

See [upstream issue #287](https://github.com/IAmParadox27/jellyfin-plugin-home-sections/issues/287) and [fix #331](https://github.com/IAmParadox27/jellyfin-plugin-home-sections/pull/331).

<details>
<summary><strong>Workaround: enable the rows for your account</strong></summary>

This command adds the selected rows to your account while preserving your other home-screen sections. It does not change other accounts or the server configuration.

Before running it, the server administrator must install this plugin and enable the corresponding rows in Home Screen Sections.

1. Sign into your account in **Jellyfin Web**.
2. Open your browser’s developer tools with **F12** and select **Console**.
3. Paste and run the command below.
4. Check for the success message.

The command enables **Continue Reading**. Uncomment the indicated line to enable **Continue Listening** too.

```javascript
(async () => {
    const sectionIds = [
        "efc8b2c0-21bb-4f72-a6f2-2e0b9a0f1001", // Continue Reading
        // "efc8b2c0-21bb-4f72-a6f2-2e0b9a0f1002", // Continue Listening
    ];

    const url = ApiClient.getUrl("ModularHomeViews/UserSettings");

    const getSettings = () => ApiClient.fetch({
        url,
        type: "GET",
        dataType: "json"
    });

    try {
        const settings = await getSettings();

        settings.EnabledSections = [...new Set([
            ...(settings.EnabledSections || []),
            ...sectionIds
        ])];

        let saved = false;

        for (let attempt = 0; attempt < 2; attempt++) {
            await ApiClient.ajax({
                url,
                type: "POST",
                data: JSON.stringify(settings),
                contentType: "application/json"
            });

            const verified = await getSettings();

            saved = sectionIds.every(
                id => verified.EnabledSections?.includes(id)
            );

            if (saved) break;
        }

        if (!saved) {
            throw new Error(
                "The server did not retain the selection. Ask its administrator " +
                "to check the section's enabled and User Override settings."
            );
        }

        console.log(
            "Section selection saved. Reload Home. With HSS 3.0.4.0, " +
            "the administrator may need to restart Jellyfin once."
        );
    } catch (error) {
        console.error("Could not enable the section:", error);
    }
})();
```

If the rows still do not appear, ask the administrator to **restart Jellyfin**, then reload Home. Multiple users can save their selections before a single server restart.

A successful command confirms that your selection was saved. The rows still require matching books or audiobooks with saved progress.

</details>

## Build

The project uses **.NET 10**.

```sh
dotnet build src/ContinueReadingListening/ContinueReadingListening.csproj --configuration Release
```

The resulting plugin assembly is:

```text
src/ContinueReadingListening/bin/Release/net10.0/Jellyfin.Plugin.ContinueReadingListening.dll
```

The GitHub Actions Build workflow also compiles the plugin and packages an installable ZIP.

## Reporting problems

Include:

- Your Jellyfin, Home Screen Sections, and Continue Reading & Listening versions.
- Whether the row is missing, empty, or failing to resume an item.
- Relevant browser Console errors.
- Relevant Jellyfin server log entries containing `ContinueReadingListening`.

Do not include authentication tokens or API keys.

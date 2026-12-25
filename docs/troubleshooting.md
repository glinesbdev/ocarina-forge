# Troubleshooting

- **No maps appear.** Check that the dump contains `romfs/Banc/`, then choose **Load maps**.
- **Godot build fails.** Choose the Godot 4.7.2 .NET executable, make sure the .NET 8 SDK is available, and check **Build output** for the first error.
- **Wrong age opens.** Open the desired scene under `maps/child/` or `maps/adult/` in Godot's FileSystem dock.
- **Duplicate placement warning.** Keep the imported actor's original name and give each duplicate a distinct name. See [the export workflow](features/export.md#export-a-longshot-placement-mod).

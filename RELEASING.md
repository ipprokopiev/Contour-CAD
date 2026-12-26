# Release checklist

Build on Windows x64 in a clean directory as described in [Build.txt](Build.txt). Use a new three-part numeric version in Contour.csproj, UI labels, file headers and documentation. Run the full tests and review the package contents. Keep private designs, local paths and credentials out of the publish folder.

From the repository root, package a clean publish folder containing the runtime and bundled examples. Use a separate output directory that already exists.

```powershell
python package_release.py publish ..\artifacts
```

Publish the tested commit on main. Create a GitHub release tagged `vX.Y.Z` at that commit. Attach both `Contour-CAD-X.Y.Z-win-x64.zip` and its `.sha256` file before marking the release as latest. Retain the single root directory `Contour-X.Y.Z/` in the archive. Keep archives below 512 MiB compressed, 2 GiB unpacked and 20,000 entries. The updater reads the digest directly from the [GitHub Releases API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release).

Run the public download test from a writable scratch directory with the path to the just-built DLL.

```powershell
dotnet publish/Contour.dll --test --live-update
```

Check the generated report.txt and release.txt. The test only downloads and expands the asset. Run the full test suite from that copy and verify the UI. For the next release, also check the Updates dialog from the previous build.

# RobustToolbox Android 299.1.1

This port is based on upstream tag `v299.1.1` (`a8287d2e729213d262e7436227bab38430e3f136`).
Run these commands from the repository root in an environment with .NET 10 and Python 3.

```sh
git submodule update --init --recursive
git -C Lidgren.Network/Lidgren.Network apply --ignore-whitespace ../../Tools/Android/mobile-lidgren.patch
dotnet build Robust.Client/Robust.Client.csproj -c Release -p:RobustAndroid=true -p:RestoreSources=https://api.nuget.org/v3/index.json
python3 Tools/Android/package-engine.py . Robust.Android.299.1.1.zip
```

The launcher uses the ZIP as an on-demand engine. The offline sandbox builds the client and local server from Android-patched sources in the launcher repository.

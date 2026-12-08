# RobustToolbox Android 297.0.1

Apply the Android Lidgren patch after fetching the pinned submodules.

    git submodule update --init --recursive
    git -C Lidgren.Network/Lidgren.Network apply --ignore-whitespace ../../Tools/Android/mobile-lidgren.patch
    dotnet build Robust.Client/Robust.Client.csproj -c Release -p:RobustAndroid=true -p:RestoreSources=https://api.nuget.org/v3/index.json

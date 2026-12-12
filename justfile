# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

configuration := "Release"
# Programs that ship: `just aot` publishes each with NativeAOT (CI runs it).
aot_projects := "src/Reika.Settings"
prefix := env("PREFIX", "/usr/local")
destdir := env("DESTDIR", "")
export REIKA_FEED := env("REIKA_FEED", justfile_directory() / "../Avalonia/artifacts/reika-feed")

default:
    @just --list

build:
    dotnet build -c {{configuration}} -nologo

test:
    dotnet test -c {{configuration}}

run project *args:
    dotnet run --project src/{{project}} -- {{args}}

# CI treats every warning as an error, including trimming and AOT warnings.
lint:
    dotnet format --verify-no-changes
    dotnet build -c {{configuration}} -nologo -p:TreatWarningsAsErrors=true

# NativeAOT publish of every project in aot_projects into artifacts/aot;
# any warning, including trimming and AOT warnings, is an error.
aot:
    #!/bin/sh
    set -eu
    for project in {{aot_projects}}; do
        dotnet publish "$project" -c {{configuration}} -nologo -r linux-x64 -p:PublishAot=true \
            -p:TreatWarningsAsErrors=true -o "artifacts/aot/$(basename "$project")"
    done

# The settings app, published with NativeAOT, into
# $DESTDIR$PREFIX/lib/reika-settings (the path the compositor's allow list
# names), with a link in bin and its desktop entry.
install: aot
    @just destdir="{{destdir}}" prefix="{{prefix}}" install-built

# What `just aot` built, without building: the program and its native
# libraries, not its symbols or documentation.
install-built:
    install -Dm755 -t "{{destdir}}{{prefix}}/lib/reika-settings" artifacts/aot/Reika.Settings/reika-settings artifacts/aot/Reika.Settings/*.so
    install -d "{{destdir}}{{prefix}}/bin"
    ln -sf ../lib/reika-settings/reika-settings "{{destdir}}{{prefix}}/bin/reika-settings"
    install -Dm644 -t "{{destdir}}{{prefix}}/share/applications" packaging/org.reika.Settings.desktop

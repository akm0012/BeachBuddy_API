#!/bin/sh
set -eu
cd "$(dirname "$0")"
if [ -x "$HOME/.dotnet/beachbuddy-10/dotnet" ]; then
    export DOTNET_ROOT="$HOME/.dotnet/beachbuddy-10"
    export PATH="$DOTNET_ROOT:$PATH"
fi
exec dotnet run --project tests/BeachBuddy.Local -c Test --no-launch-profile -- "$@"

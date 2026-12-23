#!/bin/sh
# Only invoke for a trusted, restored project. Preserve a failed test command across the pipe.
case "$0" in
    */*) cli="${0%/*}/EditBear.dll" ;;
    *)   cli="./EditBear.dll" ;;
esac
if [ ! -f "$cli" ]; then
    echo 'Run test.sh beside the built EditBear.dll.' >&2
    exit 1
fi

{
    status=0
    dotnet test --no-restore --nologo --tl:off "$@" 2>&1 || status=$?
    printf '\ndotnet test exit code %s\n' "$status"
} | dotnet "$cli" diagnostics --test

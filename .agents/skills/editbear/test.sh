#!/bin/sh
# Only invoke for a trusted, restored project. Preserve the SDK status across the pipe.
case "${OS-}:$0" in
    Windows_NT:*\\test.sh) cli="${0%\\*}/EditBear.dll" ;;
    */*) cli="${0%/*}/EditBear.dll" ;;
    *)   cli="./EditBear.dll" ;;
esac
if [ ! -f "$cli" ]; then
    echo 'Run test.sh beside the built EditBear.dll.' >&2
    exit 1
fi

operation=test
if [ "${1-}" = --build-only ]; then
    operation=build
    shift
fi

{
    status=0
    dotnet "$operation" --no-restore --nologo --tl:off "$@" 2>&1 || status=$?
    printf '\ndotnet %s exit code %s\n' "$operation" "$status"
} | dotnet "$cli" diagnostics "--$operation"

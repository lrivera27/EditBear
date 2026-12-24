#!/bin/sh
# Only invoke for a trusted, restored project that builds the edited source.
case "${OS-}:$0" in
    Windows_NT:*\\fix.sh) dir="${0%\\*}" ;;
    */*) dir="${0%/*}" ;;
    *)   dir=. ;;
esac

build_only=
if [ "${1-}" = --build-only ]; then
    build_only=1
    shift
fi

for last do :; done
if [ "$#" -lt 3 ] || [ "$last" != --apply ]; then
    echo 'Use sh fix.sh [--build-only] Project [-c Release] [--filter Filter] [-m:4] File.cs [--in Method] --replace Old New --apply' >&2
    exit 1
fi

target=$1
shift
case "$target" in
    [-@]*|*.[dD][lL][lL]|*.[eE][xX][eE]) echo 'Pass the test project or build target first.' >&2; exit 1 ;;
esac
if [ ! -e "$target" ] || [ ! -f "$dir/test.sh" ] || [ ! -f "$dir/EditBear.dll" ]; then
    echo 'Supply an existing test project or build target and keep fix.sh beside test.sh and EditBear.dll.' >&2
    exit 1
fi

# Keep the build enabled and forward the rest of the edit verbatim.
configuration=
filter=
workers=
while [ "$#" -gt 0 ]; do
    case "$1" in
        -m:*)
            limit=${1#-m:}
            case "$limit" in
                ''|0*|*[!0-9]*|?????*) limit=0 ;;
            esac
            if [ -n "$workers" ] || [ "$limit" -lt 1 ] || [ "$limit" -gt 1024 ]; then
                echo 'Supply one MSBuild worker limit from -m:1 to -m:1024.' >&2
                exit 1
            fi
            workers=$1
            shift
            continue ;;
        --filter)
            if [ -n "$build_only" ]; then
                echo 'Use --filter only with tests.' >&2
                exit 1
            fi
            ;;
        -c) ;;
        *) break ;;
    esac
    case "$2" in
        ''|-*) echo "Supply one value for $1." >&2; exit 1 ;;
    esac
    case "$1" in
        -c)       previous=$configuration; configuration=$2 ;;
        --filter) previous=$filter; filter=$2 ;;
    esac
    if [ -n "$previous" ]; then
        echo "Supply one value for $1." >&2
        exit 1
    fi
    shift 2
done

run_editbear_checks() {
    set -- "$target"
    if [ -n "$configuration" ]; then set -- "$@" -c "$configuration"; fi
    if [ -n "$filter" ]; then set -- "$@" --filter "$filter"; fi
    if [ -n "$workers" ]; then set -- "$@" "$workers"; fi
    if [ -n "$build_only" ]; then set -- --build-only "$@"; fi
    sh "$dir/test.sh" "$@"
}

dotnet "$dir/EditBear.dll" --summary edit "$@" && run_editbear_checks

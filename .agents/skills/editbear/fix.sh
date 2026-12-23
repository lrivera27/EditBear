#!/bin/sh
# Only invoke for a trusted, restored test project that builds the edited source.
case "$0" in
    */*) dir="${0%/*}" ;;
    *)   dir=. ;;
esac

for last do :; done
if [ "$#" -lt 3 ] || [ "$last" != --apply ]; then
    echo 'Use sh fix.sh Tests [-c Release] [--filter Filter] File.cs [--in Method] --replace Old New --apply' >&2
    exit 1
fi

target=$1
shift
case "$target" in
    [-@]*|*.[dD][lL][lL]|*.[eE][xX][eE]) echo 'Pass the test project path first.' >&2; exit 1 ;;
esac
if [ ! -e "$target" ] || [ ! -f "$dir/test.sh" ] || [ ! -f "$dir/EditBear.dll" ]; then
    echo 'Supply an existing test project and keep fix.sh beside test.sh and EditBear.dll.' >&2
    exit 1
fi

# Keep the build enabled and forward the rest of the edit verbatim.
configuration=
filter=
while [ "$1" = -c ] || [ "$1" = --filter ]; do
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

run_editbear_tests() {
    set -- "$target"
    if [ -n "$configuration" ]; then set -- "$@" -c "$configuration"; fi
    if [ -n "$filter" ]; then set -- "$@" --filter "$filter"; fi
    sh "$dir/test.sh" "$@"
}

dotnet "$dir/EditBear.dll" --summary edit "$@" && run_editbear_tests

#!/usr/bin/env bash
# Builds a .sig key container from a .pfx with openssl, as the owner's script does (docs/dev/p-certificate-services.md 3.2):
# "<N>__<F>__\n", the person's certificate as PEM (N bytes), then `openssl enc -aes-256-cbc -salt -md sha256` over the key as
# unencrypted PKCS#8 PEM, with the password of the .pfx. Until the owner decides on committing their script (3.11 item 5),
# this restates its openssl commands for the interop test 2 of 3.2; it names nothing of the owner's organisation.
#
#   make-sig.sh <file.pfx> <password file> <flag: 01 or 00> <output.sig>
#
# The password is passed only as "file:" (never on a command line); the clear key lives in a private temporary folder that
# is removed on exit. Test use only – throwaway keys and passwords.
set -euo pipefail

pfx=$1
password_file=$2
flag=$3
output=$4

umask 077
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

openssl pkcs12 -in "$pfx" -clcerts -nokeys -passin "file:$password_file" | openssl x509 -out "$work/cert.pem"
openssl pkcs12 -in "$pfx" -nocerts -nodes -passin "file:$password_file" | openssl pkey -out "$work/key.pem"

size=$(( $(wc -c < "$work/cert.pem") ))
printf '%s__%s__\n' "$size" "$flag" > "$output"
cat "$work/cert.pem" >> "$output"
openssl enc -aes-256-cbc -salt -md sha256 -in "$work/key.pem" -pass "file:$password_file" >> "$output"

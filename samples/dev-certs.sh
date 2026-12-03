#!/usr/bin/env bash
# Writes the development certificates the container in docker-compose.yml needs, into samples/certs/:
#
#   signing.pfx     signs the tokens (MagicLink__SigningCertificate__Path)
#   encryption.pfx  encrypts the authorization codes and other tokens only MagicLink.NET reads
#   tls.pfx         Kestrel's HTTPS certificate for localhost and 127.0.0.1
#   ca.crt          the local certificate authority that signed tls.pfx; give it to the device-flow sample
#                   with --ca-file, or trust it in a browser
#   certs.env       the password of the three PKCS#12 files, as the environment variables the container reads
#
# Every run makes a fresh random password and new keys, and nothing of it is committed: samples/.gitignore ignores the
# folder. The authority's private key is deleted once it signed tls.pfx, so it cannot sign anything else.
#
# For development only. A real deployment keeps long-lived signing and encryption certificates as secrets and gets
# its TLS certificate from a real certificate authority, or ends TLS at a proxy.
#
# Usage: samples/dev-certs.sh [--force]    (--force replaces existing certificates)
set -euo pipefail

out="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/certs"

if [ -e "$out/certs.env" ] && [ "${1:-}" != "--force" ]; then
  echo "$out already holds certificates. Run with --force to replace them." >&2
  exit 1
fi

command -v openssl > /dev/null || { echo "openssl is needed; install it first." >&2; exit 1; }

# Every file starts readable by you alone, so the keys and the password are never readable by others, not even
# briefly. The files the container must read are opened up below, once they are complete.
umask 077

mkdir -p "$out"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

password="$(openssl rand -hex 24)"

# A self-signed certificate with an RSA key, for OpenIddict to sign or encrypt with, as a PKCS#12 file.
key_certificate() {
  local name="$1" usage="$2"
  openssl req -x509 -newkey rsa:2048 -nodes -days 365 -sha256 \
    -subj "/CN=MagicLink.NET sample $name" \
    -addext "keyUsage=critical,$usage" \
    -addext "basicConstraints=critical,CA:FALSE" \
    -keyout "$work/$name.key" -out "$work/$name.crt" 2> /dev/null
  openssl pkcs12 -export -name "MagicLink.NET sample $name" \
    -inkey "$work/$name.key" -in "$work/$name.crt" \
    -passout "pass:$password" -out "$out/$name.pfx"
}

key_certificate signing digitalSignature
key_certificate encryption keyEncipherment

# A local certificate authority, and a TLS certificate for localhost signed by it.
openssl req -x509 -newkey rsa:2048 -nodes -days 365 -sha256 \
  -subj "/CN=MagicLink.NET samples local CA" \
  -addext "basicConstraints=critical,CA:TRUE,pathlen:0" \
  -addext "keyUsage=critical,keyCertSign,cRLSign" \
  -keyout "$work/ca.key" -out "$out/ca.crt" 2> /dev/null

openssl req -newkey rsa:2048 -nodes -sha256 -subj "/CN=localhost" \
  -keyout "$work/tls.key" -out "$work/tls.csr" 2> /dev/null
cat > "$work/tls.ext" <<'EXT'
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=DNS:localhost,IP:127.0.0.1
EXT
openssl x509 -req -in "$work/tls.csr" -CA "$out/ca.crt" -CAkey "$work/ca.key" -CAcreateserial -CAserial "$work/ca.srl" \
  -days 365 -sha256 -extfile "$work/tls.ext" -out "$work/tls.crt" 2> /dev/null
openssl pkcs12 -export -name "MagicLink.NET sample TLS" \
  -inkey "$work/tls.key" -in "$work/tls.crt" -certfile "$out/ca.crt" \
  -passout "pass:$password" -out "$out/tls.pfx"

cat > "$out/certs.env" <<ENV
MagicLink__SigningCertificate__Password=$password
MagicLink__EncryptionCertificate__Password=$password
ASPNETCORE_Kestrel__Certificates__Default__Password=$password
ENV

# The container runs as a user without root rights, which must be able to read the mounted folder and the PKCS#12
# files; they are protected by the password in certs.env. Docker Compose reads certs.env as you and passes the
# password as environment variables, so certs.env stays readable by you alone.
chmod 755 "$out"
chmod 644 "$out"/*.pfx "$out/ca.crt"

echo "Wrote signing.pfx, encryption.pfx, tls.pfx, ca.crt and certs.env to $out."

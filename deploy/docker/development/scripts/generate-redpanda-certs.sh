#!/bin/sh
set -eu

mkdir -p /certs

if [ -s /certs/ca.crt ] && [ -s /certs/broker.crt ] && [ -s /certs/broker.key ]; then
  echo "Redpanda development certificates already exist; keeping them."
  exit 0
fi

rm -f /certs/ca.crt /certs/broker.crt /certs/broker.key /certs/ca.srl

apk add --no-cache openssl >/dev/null

cat > /tmp/broker.ext <<'EOF'
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=DNS:redpanda,DNS:localhost,IP:127.0.0.1
EOF

# Private CA key is temporary and is deleted after signing the broker certificate.
openssl req -x509 -newkey rsa:3072 -sha256 -days 3650 -nodes \
  -keyout /tmp/ca.key \
  -out /certs/ca.crt \
  -subj "/CN=microservices-local-development-CA" \
  -addext "basicConstraints=critical,CA:TRUE" \
  -addext "keyUsage=critical,keyCertSign,cRLSign"

openssl req -new -newkey rsa:2048 -nodes \
  -keyout /certs/broker.key \
  -out /tmp/broker.csr \
  -subj "/CN=redpanda"

openssl x509 -req -sha256 -days 825 \
  -in /tmp/broker.csr \
  -CA /certs/ca.crt \
  -CAkey /tmp/ca.key \
  -CAcreateserial \
  -out /certs/broker.crt \
  -extfile /tmp/broker.ext

# Redpanda's container process must be able to read the PEM files.
chmod 444 /certs/ca.crt /certs/broker.crt /certs/broker.key
rm -f /tmp/ca.key /tmp/broker.csr /tmp/broker.ext /certs/ca.srl

echo "Generated local Redpanda CA and broker certificate in ./.local/redpanda-certs"

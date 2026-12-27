# Makes a signing key for the Android app. Run as: source .github/make-key.sh <empty folder>
# Sets KEYSTORE (the key as text) and KEYSTORE_PASSWORD, the two values the build reads from the repository's secrets.
mkdir -p "$1"
export KEYSTORE_PASSWORD=$(openssl rand -hex 16)
openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -sha256 -days 18250 -subj "/CN=Drone Synth" -keyout "$1/key.pem" -out "$1/cert.pem" 2>/dev/null
openssl pkcs12 -export -name dronesynth -inkey "$1/key.pem" -in "$1/cert.pem" -passout env:KEYSTORE_PASSWORD -out "$1/release.p12"
export KEYSTORE=$(base64 -w0 "$1/release.p12")
rm "$1/key.pem" "$1/cert.pem"

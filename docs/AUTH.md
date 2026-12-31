# Client verification

The `auth` plugin checks that every player in a room is signed in on the API, on a device the API knows. It
works for the full mod, the connect-only mod and the bots. Clients answer by themselves; players see nothing
unless something is wrong.

## Why

The game sends its session token to the Photon server when it signs in. Photon traffic is not protected by
TLS, so a token that was read there could be used by somebody else. With this plugin a token alone is not
enough: the client also has to show a secret that only ever travels over HTTPS.

## How it works

```
 client                          API (HTTPS)                     Photon server
   |  sign in                        |                                |
   |-------------------------------->|                                |
   |  session token, device secret   |                                |
   |<--------------------------------|                                |
   |  join a room                    |                                |
   |----------------------------------------------------------------->|
   |  nb.auth { v, nonce }           |                                |
   |<-----------------------------------------------------------------|
   |  POST /nebula/pass { secret }   |                                |
   |-------------------------------->|                                |
   |  { pass, key, expires }         |                                |
   |<--------------------------------|                                |
   |  auth { pass, nonce, proof }    |                                |
   |----------------------------------------------------------------->|
   |  nb.auth.ok { proof }           |                                |
   |<-----------------------------------------------------------------|
```

| Value | Made of |
|---|---|
| `pass` | `1\|id\|user id\|player or bot\|expiry in ms` |
| `key` | `HMAC-SHA256(photon.key, "nebula-pass\n" + pass)` |
| client's `proof` | `HMAC-SHA256(key, "nebula-client\n" + server nonce + "\n" + client nonce)` |
| server's `proof` | `HMAC-SHA256(key, "nebula-server\n" + server nonce + "\n" + client nonce)` |

All results are lowercase hex, and `key` is used in that form. `photon.key` is a random file in the data
folder that the API and the Photon server share. Keep it as private as the database.

What follows from this:

- **A pass can't be forged or changed.** Its key depends on every character of it.
- **An answer can't be replayed.** Each challenge has a new nonce and takes one answer. Each pass is accepted
  once and expires after two minutes.
- **A pass belongs to one account** and says whether that account is a bot. Both have to match the connection.
- **The key never goes over Photon**, and the client checks the server's proof in return.
- **Verification is renewed** every ten minutes. Banning somebody, revoking a device or removing a bot owner's
  staff role therefore also ends sessions in the game.
- **It fails closed.** An error inside the plugin refuses the request, and the plugin is never switched off
  for failing.

Until a client is verified, its staff commands and calls to other players are refused.

## The device secret

| Client | Secret | Kept |
|---|---|---|
| Mod | the device key from `POST /nebula/keys` | encrypted with Windows data protection |
| Bot | `x-nebula-secret` from signing in | in memory |

A session accepts one secret, the first one it is shown, and can make one device key. A copied token therefore
can't be used to add a device after the owner's client did. Removing a device on the website takes effect at
the next renewal.

## Settings

```json
"plugins": {
  "auth": { "required": true, "graceSeconds": 120, "renewMinutes": 10, "exemptVersions": [] }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `required` | `true` | disconnect clients that aren't verified; `false` only writes them to the log |
| `graceSeconds` | `120` | time from entering a room to being verified, 10 to 600; includes loading the world |
| `renewMinutes` | `10` | how often to verify again, 0 to 1440; 0 for never |
| `exemptVersions` | `[]` | versions of the game that may stay unverified, such as `"2018.4.4p4"` |

To introduce it on a server that people already use, start with `"required": false`, let everybody update,
watch the log for `not verified`, and then set it to `true`.

The mods for 2018 and 2025 clients can't answer challenges yet. Their versions have to be exempt when `required`
is on. A client states its own version, so an exemption also lets in whoever claims that version: list as few as
possible. The bots of all three mods do verify.

## Limits

This proves that a client holds the secrets of an account. It doesn't prove that the client's program is
unchanged. The checks on what players may send are in `Photon/src/photon/guard.cc` and always apply.

A stolen session token still works on the web API until it is signed out.

## Tests

`Photon/tests/auth_test.cc` covers the passes and the plugin. `API/tests/conformance/auth.test.js` runs the whole
exchange against the real server. `Client/Mono/bots/Protocol/PhotonPass.cs` is the client's half.

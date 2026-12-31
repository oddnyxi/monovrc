# Putting it on a server

Any x86-64 VPS with Ubuntu or Debian will do. `uname -m` should say `x86_64`; for `aarch64`, build the
server on that machine first ([DEVELOPMENT.md](DEVELOPMENT.md)).

## Install

On your PC:

    scp monovrc.zip root@YOUR.VPS.IP:/root/

On the server:

    apt install -y unzip
    unzip -o monovrc.zip && cd MonoVRC
    bash install.sh --domain example.com --dry-run    # look first, changes nothing
    bash install.sh --domain example.com

Running it again updates or repairs the install.

It uses its own user, its own folders (`/opt`, `/etc` and `/var/lib/nebula-vrc`), one service
(`nebula-vrc`) and one new nginx or Caddy site. If the domain already has a site, that stays and this one
goes on `vrc.<domain>`. If UDP 5055 or TCP 8088 is taken, it picks another port. If nginx refuses the new
site, it is taken out again.

## From version 2, the Node.js server

Run the same command. The installer finds the old version and brings over accounts, passwords, friends,
groups, worlds, avatars and pictures. It copies: the old files stay in `/var/lib/nebula-vrc/data`. If the
new version doesn't start, the old one is started again.

What goes away: things placed in worlds, jukeboxes and their uploaded songs and videos, and Nebula Voice.
Players need the new client mod; with the old one, the parts that used these do nothing. Everyone signs
in once more.

After a week or so, when all is well, the old data can go:

    rm -r /var/lib/nebula-vrc/data

Every version you install stays in `/opt/nebula-vrc/releases`. Delete old ones when you like; `current`
shows which one is in use.

## Cloudflare

The installer prints two records with your IP filled in and waits for them.

| Type | Name | Proxy |
|---|---|---|
| A | `vrc`, or `@` if the domain has no other site | Proxied, orange |
| A | `pun` | **DNS only, grey** |

Set SSL/TLS to Full or Full (strict). Turn Bot Fight Mode off, or the game is blocked.

To have the records made for you, make an API token with Zone > DNS > Edit and run
`CF_API_TOKEN=... bash install.sh`. It only adds missing records.

## Worlds and avatars that come with the game

From your PC, then on the server:

    scp -r "<game folder>\VRChat_Data\StreamingAssets" root@YOUR.VPS.IP:/root/StreamingAssets
    nebula-vrc import /root/StreamingAssets

## What members need

- **The client mod:** `https://<site>/downloads/nebula-client.zip`, already pointed at your server. It
  needs a 2022.2.1 client with MelonLoader 0.5.4.
- **The Unity package:** `https://<site>/downloads/nebulaware-uploader.unitypackage`, for uploading from Unity.
  Uploading a finished `.vrca` or `.vrcw` on the website works too.

The game runs Unity 2019.4.31f1 and can't open what a newer Unity made, so such uploads are refused with
an explanation.

## Looking after it

`nebula-vrc` lists everything it can do: `status`, `logs`, `check`, `add-user`, `reset-password`, `role`,
`backup`, `restore`, `update <zip>`, `uninstall`. Commands run inside the live server, so nobody is
disconnected.

A backup is made every night and the newest 14 are kept in `/var/lib/nebula-vrc-backups`. They hold
accounts, friends and groups. Uploaded files are not in them; copy `/var/lib/nebula-vrc/server/files`
yourself if you want them safe.

Anyone can sign up. For invite only, set `"allowRegistration": false` in `/etc/nebula-vrc/config.json`,
run `nebula-vrc restart`, and make accounts with `nebula-vrc add-user`.

## Settings

They are in `/etc/nebula-vrc/config.json`. [CONFIGURATION.md](CONFIGURATION.md) lists them all.

# Notices

Distributed under GPL-3.0 (see `LICENSE`). No warranty.

This is a rewrite of NebulaBots/MonoVRC that targets the **local private server**
only. It carries over small pieces of the original NebulaBots source (the value
types in `Types/`, the event-code names in `Photon/EventCodes.cs`) under the same
licence.

The wire protocol, GpBinaryV18 codec and Diffie-Hellman/AES handshake in
`Protocol/` are ports of the local server's own Node code (`photon/*.js`), which is
itself adapted from **Segually/photon-server** (GPL-3.0,
https://github.com/Segually/photon-server). Keep this file and `LICENSE` if you
pass it on.

`Vendor/Concentus/` is part of **Concentus** (BSD, see the `LICENSE` in there), which encodes the sounds bots make.

`Vendor/NLayer/` is **NLayer** (MIT, see the `LICENSE` in there), which reads mp3 files.

Not affiliated with VRChat Inc. or Exit Games. Ships no Photon SDK or game code.

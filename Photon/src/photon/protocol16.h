// SPDX-License-Identifier: GPL-3.0-only
// GpBinaryV16, which games used before V18: big endian, with letters for types. The server itself
// only handles V18. Messages from older games are converted to V18 on arrival, and messages to them
// are converted back on departure, so games of both kinds can share a room.
#pragma once

#include "base/bytes.h"

namespace nebula::photon {

Buffer to_v18(Bytes message);
Buffer to_v16(Bytes message);

}  // namespace nebula::photon

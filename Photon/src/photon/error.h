// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <stdexcept>

namespace nebula::photon {

/// A client sent something that violates the protocol. The message holds no client data.
struct ProtocolError : std::runtime_error {
  using std::runtime_error::runtime_error;
};

}  // namespace nebula::photon

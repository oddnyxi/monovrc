// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <filesystem>
#include <string>

#include "store/store.h"

namespace nebula {

/// Imports store.json and the files of Nebulaware 2 (the Node.js server) from its data folder. The
/// old files stay unchanged; they are hard-linked or copied. Returns a summary. Throws if the new
/// store already has accounts.
std::string import_legacy(Store& store, const std::filesystem::path& from);

}  // namespace nebula

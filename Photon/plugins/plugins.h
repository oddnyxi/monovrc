// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <span>

#include "photon/plugin.h"

namespace nebula::plugins {

/// All built-in plugins, by name. CMake generates the list from the folders in this directory.
std::span<const photon::PluginEntry> available();

}  // namespace nebula::plugins

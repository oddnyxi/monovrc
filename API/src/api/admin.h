// SPDX-License-Identifier: GPL-3.0-only
// The owner's command-line operations. The same code runs inside the server while it is up, and
// directly on the data folder while it is not.
#pragma once

#include <string_view>

#include "api/http.h"
#include "base/config.h"
#include "store/store.h"

namespace nebula::api {

/// Throws HttpError with a message for the owner.
json run_admin_command(Store& store, const Config& config, std::string_view command,
                       const json& arguments);

}  // namespace nebula::api

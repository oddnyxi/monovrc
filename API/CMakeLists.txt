# SPDX-License-Identifier: GPL-3.0-only
add_library(nebula_api STATIC
  src/store/database.cc
  src/store/store.cc
  src/api/admin.cc
  src/api/content.cc
  src/api/context.cc
  src/api/http.cc
  src/api/pipeline.cc
  src/api/server.cc
  src/api/views.cc
  src/api/website.cc
  src/api/routes/auth.cc
  src/api/routes/contents.cc
  src/api/routes/devices.cc
  src/api/routes/favorites.cc
  src/api/routes/files.cc
  src/api/routes/friends.cc
  src/api/routes/groups.cc
  src/api/routes/instances.cc
  src/api/routes/moderation.cc
  src/api/routes/system.cc
  src/api/routes/users.cc
  src/app/legacy_import.cc)
target_include_directories(nebula_api PUBLIC ${CMAKE_CURRENT_SOURCE_DIR}/src)
target_link_libraries(nebula_api PUBLIC nebula_photon SQLite::SQLite3)

# The server executable: the API, the website and the Photon server in one process.
add_executable(nebulad src/app/main.cc)
target_link_libraries(nebulad PRIVATE nebula_api nebula_plugins)
target_compile_definitions(nebulad PRIVATE NEBULA_VERSION="${PROJECT_VERSION}")

if(NEBULA_STATIC)
  # A single static binary that runs on any x86-64 Linux.
  target_link_options(nebulad PRIVATE -static -s)
endif()

if(BUILD_TESTING)
  add_subdirectory(tests)
endif()

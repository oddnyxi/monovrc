# SPDX-License-Identifier: GPL-3.0-only
# The Photon game server and the base code (settings, logging, cryptography) it shares with the API.
# It does not depend on the API and can be built and tested without it.
add_library(nebula_photon STATIC
  src/base/access_pass.cc
  src/base/config.cc
  src/base/crypto.cc
  src/base/log.cc
  src/base/text.cc
  src/photon/game_server.cc
  src/photon/game_server_rooms.cc
  src/photon/game_server_vrchat.cc
  src/photon/guard.cc
  src/photon/key_exchange.cc
  src/photon/message.cc
  src/photon/plugin_bridge.cc
  src/photon/plugin_list.cc
  src/photon/protocol16.cc
  src/photon/room.cc
  src/photon/staff.cc
  src/photon/udp_transport.cc
  src/photon/value.cc
  src/photon/versions.cc
  src/photon/wire.cc
  src/photon/writer.cc
  src/photon/ws_transport.cc)
target_include_directories(nebula_photon PUBLIC ${CMAKE_CURRENT_SOURCE_DIR}/src)
target_link_libraries(nebula_photon PUBLIC
  Boost::headers OpenSSL::Crypto nlohmann_json::nlohmann_json Threads::Threads)
target_compile_definitions(nebula_photon PUBLIC
  BOOST_ASIO_NO_DEPRECATED BOOST_ERROR_CODE_HEADER_ONLY JSON_USE_IMPLICIT_CONVERSIONS=1)
if(WIN32)
  target_compile_definitions(nebula_photon PUBLIC _WIN32_WINNT=0x0A00 NOMINMAX WIN32_LEAN_AND_MEAN)
  target_link_libraries(nebula_photon PUBLIC ws2_32 mswsock)
endif()

add_subdirectory(plugins)

if(BUILD_TESTING)
  add_subdirectory(tests)
endif()

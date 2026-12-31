# SPDX-License-Identifier: GPL-3.0-only
add_executable(photon_tests
  main.cc
  auth_test.cc
  codec_test.cc
  crypto_test.cc
  guard_test.cc
  plugins_test.cc
  room_test.cc
  versions_test.cc)
target_link_libraries(photon_tests PRIVATE nebula_photon nebula_plugins doctest::doctest)
add_test(NAME photon COMMAND photon_tests)

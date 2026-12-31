# SPDX-License-Identifier: GPL-3.0-only
add_executable(api_tests
  unit/main.cc
  unit/store_test.cc
  unit/text_test.cc)
target_link_libraries(api_tests PRIVATE nebula_api doctest::doctest)
add_test(NAME api COMMAND api_tests)

# Conformance tests: real clients against the running server, checked for the Node.js server's behaviour.
find_program(NODE node)
if(NODE)
  file(GLOB CONFORMANCE ${CMAKE_CURRENT_SOURCE_DIR}/conformance/*.test.js)
  add_test(NAME conformance COMMAND ${NODE} --test --test-concurrency=2 ${CONFORMANCE})
  set_tests_properties(conformance PROPERTIES
    ENVIRONMENT "NEBULAD=$<TARGET_FILE:nebulad>" TIMEOUT 600)
endif()

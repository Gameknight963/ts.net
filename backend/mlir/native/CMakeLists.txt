cmake_minimum_required(VERSION 3.25)
project(TsnetMlir LANGUAGES C CXX)

# Ordinary LLVM/MLIR installations provide imported targets. The optional
# Windows SDK mode also accepts the static conda development packages without
# requiring their unrelated command-line tools to be installed.
if(TSNET_MLIR_SDK AND TSNET_LLVM_SDK AND WIN32)
  set(MLIR_INCLUDE_DIRS "${TSNET_MLIR_SDK}/include")
  set(LLVM_INCLUDE_DIRS "${TSNET_LLVM_SDK}/include")
  file(GLOB mlir_libs "${TSNET_MLIR_SDK}/lib/MLIR*.lib")
  file(GLOB llvm_libs "${TSNET_LLVM_SDK}/lib/LLVM*.lib")
  if(NOT mlir_libs OR NOT llvm_libs)
    message(FATAL_ERROR "The SDK paths must contain MLIR/LLVM static libraries")
  endif()
  set(bridge_libs ${mlir_libs} ${llvm_libs} ws2_32 psapi shell32 ole32 uuid advapi32 ntdll)
else()
  find_package(MLIR 19.1.7 EXACT REQUIRED CONFIG)
  set(bridge_libs MLIRParser MLIRPass MLIRTransforms MLIRArithDialect
    MLIRControlFlowDialect MLIRFuncDialect MLIRFuncInlinerExtension
    MLIRMemRefDialect MLIRUBDialect MLIRControlFlowInterfaces MLIRMemorySlotInterfaces MLIRAnalysis)
endif()

add_library(tsnet_mlir SHARED bridge.cpp snapshot.cpp tsnet_dialect.cpp guarded_loop_reads.cpp guarded_loop_stores.cpp guarded_byte_reads.cpp prove_byte_indices.cpp guarded_byte_loops.cpp regexp_match_views.cpp integer_results.cpp constant_capture_arguments.cpp scalar_repacks.cpp increment_number_indices.cpp move_number_indices.cpp scalar_spreads.cpp scalar_records.cpp inline_typed.cpp reuse_static_reads.cpp)
target_sources(tsnet_mlir PRIVATE string_scans.cpp)
target_sources(tsnet_mlir PRIVATE narrow_character_indices.cpp)
target_sources(tsnet_mlir PRIVATE fold_uint32_bitwise_reads.cpp)
target_sources(tsnet_mlir PRIVATE narrow_integer_quotients.cpp)
target_compile_features(tsnet_mlir PRIVATE cxx_std_17)
target_include_directories(tsnet_mlir SYSTEM PRIVATE ${MLIR_INCLUDE_DIRS} ${LLVM_INCLUDE_DIRS})
target_link_libraries(tsnet_mlir PRIVATE ${bridge_libs})
set_target_properties(tsnet_mlir PROPERTIES CXX_VISIBILITY_PRESET hidden VISIBILITY_INLINES_HIDDEN YES)
if(MSVC)
  target_compile_options(tsnet_mlir PRIVATE /EHsc /bigobj)
  target_compile_definitions(tsnet_mlir PRIVATE _CRT_SECURE_NO_WARNINGS NOMINMAX)
endif()

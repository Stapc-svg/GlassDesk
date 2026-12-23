#!/bin/sh
# Builds GlassDesk for Windows on Linux. Needs Ubuntu's rustc-1.97, cargo-1.97, rust-1.97-src and gcc/g++-mingw-w64-x86-64-posix.
# On Windows itself, "cargo build --release" is enough.
cd "$(dirname "$0")" || exit 1
export PATH=/usr/lib/rust-1.97/bin:$PATH RUSTC_BOOTSTRAP=1 CARGO_TARGET_DIR="${CARGO_TARGET_DIR:-target}-win" CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER=x86_64-w64-mingw32-gcc-posix CC_x86_64_pc_windows_gnu=x86_64-w64-mingw32-gcc-posix AR_x86_64_pc_windows_gnu=x86_64-w64-mingw32-ar
# Ubuntu leaves one line out of the Rust source that Windows needs. Point RUST_LIB at a copy of /usr/src/rustc-1.97*/library with this added to std/Cargo.toml:
#   [target."cfg(windows)".dependencies]  windows-link = { path = "../windows_link" }
[ -n "$RUST_LIB" ] && export __CARGO_TESTS_ONLY_SRC_ROOT="$RUST_LIB"
exec cargo build -Zbuild-std=std,panic_unwind --target x86_64-pc-windows-gnu "$@"

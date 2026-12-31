#!/bin/sh
# Makes ../bay.wasm. Needs Rust with the target wasm32-unknown-unknown (Ubuntu: libstd-rust-1.97-dev-wasm32).
cd "$(dirname "$0")" || exit 1
t=$(mktemp -d); o="--edition 2021 --target wasm32-unknown-unknown -C opt-level=s -C panic=abort"
rustc $o --crate-type rlib --crate-name tiny_skia pixmap.rs -o "$t/libtiny_skia.rlib" && rustc $o -C lto=fat -C codegen-units=1 -C strip=symbols --crate-type cdylib --crate-name bay --extern tiny_skia="$t/libtiny_skia.rlib" lib.rs -o ../bay.wasm && ls -l ../bay.wasm
rm -r "$t"

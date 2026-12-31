//! The pixel landscape of scene() for the website: the same code as in the app (rust/src/bay.rs), as WebAssembly. build.sh makes bay.wasm from it.
#[path = "../../rust/src/bay.rs"]
#[allow(dead_code)]
mod bay;
use bay::Scene;

/// Room for the numbers and the name of the place that the page writes before a call.
static mut INPUT: [f32; 64] = [0.0; 64];
#[no_mangle] pub extern "C" fn input() -> *mut f32 { &raw mut INPUT as *mut f32 }
/// place: 0 the bay, 1 mountains, 2 a city. Gives back a picture of w × h dots that can be painted again and again.
#[no_mangle] pub extern "C" fn open(place: u32, w: u32, h: u32) -> *mut Scene { Box::into_raw(Box::new(Scene::new(["bay", "mountains", "city"][place.min(2) as usize], w as usize, h as usize))) }
/// # Safety
/// `s` comes from open() and wasn't closed yet.
#[no_mangle] pub unsafe extern "C" fn paint(s: *mut Scene, time: f32) -> *const u8 { let l: [f32; 64] = *(&raw const INPUT); (*s).paint(&l[..26], time).data().as_ptr() }
/// # Safety
/// `s` comes from open() and wasn't closed yet.
#[no_mangle] pub unsafe extern "C" fn close(s: *mut Scene) { drop(Box::from_raw(s)) }

//! Stands in for tiny-skia, which draws in the app: bay.rs only needs a place for its dots.
pub struct Pixmap(Vec<u8>);
impl Pixmap { pub fn new(w: u32, h: u32) -> Option<Pixmap> { Some(Pixmap(vec![0; (w * h * 4) as usize])) } pub fn data_mut(&mut self) -> &mut [u8] { &mut self.0 } pub fn data(&self) -> &[u8] { &self.0 } }

extern crate libc;

// Creates a new instance of Blake3 Hasher
#[no_mangle]
pub extern "C" fn blake3_new() -> *mut blake3::Hasher {
  return Box::into_raw(Box::new(blake3::Hasher::new()));
}

// Creates a new instance of Blake3 Hasher from keyed
#[no_mangle]
pub extern "C" fn blake3_new_keyed(ptr: *const u8) -> *mut blake3::Hasher {
    let array = ptr as *const [u8; blake3::KEY_LEN];
    return Box::into_raw(Box::new(blake3::Hasher::new_keyed(unsafe { &*array })));
}

// Creates a new instance of Blake3 Hasher from keyed
#[no_mangle]
pub extern "C" fn blake3_new_derive_key(ptr: *const u8, size: libc::size_t) -> *mut blake3::Hasher {
    let slice = unsafe { std::slice::from_raw_parts(ptr as *const u8, size as usize) };
    let st = std::string::String::from_utf8_lossy(slice).into_owned();
    return Box::into_raw(Box::new(blake3::Hasher::new_derive_key(&st)));
}

// Each clone is owned and freed independently by the caller.
#[no_mangle]
pub extern "C" fn blake3_clone(hasher: *const blake3::Hasher) -> *mut blake3::Hasher {
    let source = unsafe { &*hasher };
    Box::into_raw(Box::new(source.clone()))
}

#[no_mangle]
pub extern "C" fn blake3_count(hasher: *const blake3::Hasher) -> u64 {
    unsafe { (*hasher).count() }
}

// Deletes a Blake3 Hasher
#[no_mangle]
pub extern "C" fn blake3_delete(hasher: *mut blake3::Hasher) {
  unsafe { drop(Box::from_raw(hasher)); }
}

// Resets Blake3 hasher
#[no_mangle]
pub extern "C" fn blake3_reset(
  hasher: *mut blake3::Hasher)
{
  let hasher = unsafe { &mut *hasher };
  hasher.reset();  
}

// Blake3::hash
#[no_mangle]
pub extern "C" fn blake3_hash(
  ptr: *const u8,
  size: libc::size_t,
  ptr_out: *const u8)
{
  let slice = unsafe { std::slice::from_raw_parts(ptr as *const u8, size as usize) };
  unsafe { *(ptr_out as *mut blake3::Hash) = blake3::hash(slice); }
}

#[no_mangle]
pub extern "C" fn blake3_keyed_hash(
    key: *const [u8; blake3::KEY_LEN],
    input: *const u8,
    size: libc::size_t,
    output: *mut blake3::Hash,
) {
    let key = unsafe { &*key };
    let input = unsafe { std::slice::from_raw_parts(input, size) };
    unsafe { *output = blake3::keyed_hash(key, input); }
}

#[no_mangle]
pub extern "C" fn blake3_derive_key(
    context: *const u8,
    context_size: libc::size_t,
    material: *const u8,
    material_size: libc::size_t,
    output: *mut [u8; blake3::KEY_LEN],
) {
    let context = unsafe { std::slice::from_raw_parts(context, context_size) };
    let material = unsafe { std::slice::from_raw_parts(material, material_size) };
    let context = String::from_utf8_lossy(context);
    unsafe { *output = blake3::derive_key(&context, material); }
}

// Updates Blake3 hash with data
#[no_mangle]
pub extern "C" fn blake3_update(
  hasher: *mut blake3::Hasher,
  ptr: *const u8,
  size: libc::size_t)
{
  let hasher = unsafe { &mut *hasher };
  let slice = unsafe { std::slice::from_raw_parts(ptr as *const u8, size as usize) };
  hasher.update(slice);  
}

// Updates Blake3 hash with data
#[cfg(feature = "rayon")]
#[no_mangle]
pub extern "C" fn blake3_update_rayon(
  hasher: *mut blake3::Hasher,
  ptr: *const u8,
  size: libc::size_t)
{
  let hasher = unsafe { &mut *hasher };
  let slice = unsafe { std::slice::from_raw_parts(ptr as *const u8, size as usize) };
  hasher.update_rayon(slice);  
}

// Finalize to a 32 byte hash
#[no_mangle]
pub extern "C" fn blake3_finalize(
  hasher: *mut blake3::Hasher,
  ptr_out: *mut u8)
{
  let hasher = unsafe { &mut *hasher };
  unsafe { *(ptr_out as *mut blake3::Hash) = hasher.finalize(); }
}

// Finalize the hash and put the result into output.
#[no_mangle]
pub extern "C" fn blake3_finalize_xof(
  hasher: *mut blake3::Hasher,
  ptr_out: *mut u8,
  size: libc::size_t)
{
  let hasher = unsafe { &mut *hasher };
  let slice = unsafe { std::slice::from_raw_parts_mut(ptr_out as *mut u8, size as usize) };
  hasher.finalize_xof().fill(slice);
}

// Finalize the hash, seek to the offset in the hash stream and put the result into output.
#[no_mangle]
pub extern "C" fn blake3_finalize_seek_xof(
  hasher: *mut blake3::Hasher,
  offset: u64,
  ptr_out: *mut u8,
  size: libc::size_t)
{
  let hasher = unsafe { &mut *hasher };
  let slice = unsafe { std::slice::from_raw_parts_mut(ptr_out as *mut u8, size as usize) };
  let mut reader = hasher.finalize_xof();
  reader.set_position(offset);
  reader.fill(slice);
}
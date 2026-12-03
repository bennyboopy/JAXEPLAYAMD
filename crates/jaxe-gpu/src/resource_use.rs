//! Bounded, opt-in resource measurements and placement hints for loose windows.
use std::collections::HashMap;
use std::sync::{Mutex, OnceLock};
use std::sync::atomic::{AtomicU64, Ordering::Relaxed};

type Window = (u64, u64);
const MAX_ENTRIES: usize = 4096;
const HISTORY_FRAMES: u64 = 600;

pub(crate) fn capture() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| std::env::var_os("JAXE_RESOURCE_CAPTURE").is_some_and(|v| v == "1"))
}

pub(crate) fn adaptive() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| std::env::var_os("JAXE_RESOURCE_PLACEMENT").is_some_and(|v| v == "1"))
}

#[derive(Clone, Copy, Default)]
struct Activity {
    buffer_reads: u64,
    cpu_refresh: u64,
    gpu_writes: u64,
    upload: u64,
    readback: u64,
    last_refresh: Option<u64>,
    refresh_frames: u64,
    last_used: u64,
    backing: &'static str,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum Placement {
    Existing,
    Local,
    Mapped,
}

fn choose(activity: Activity) -> Placement {
    if activity.gpu_writes != 0 || activity.readback != 0 {
        Placement::Local
    } else if activity.refresh_frames >= 3 && activity.cpu_refresh >= 64 << 10 {
        Placement::Mapped
    } else {
        Placement::Existing
    }
}

#[derive(Default)]
struct State {
    live: HashMap<u64, (Window, Activity)>,
    retired: HashMap<Window, (u64, Placement)>,
    pipelines: HashMap<[u8; 16], u64>,
}

fn state() -> &'static Mutex<State> {
    static STATE: OnceLock<Mutex<State>> = OnceLock::new();
    STATE.get_or_init(|| Mutex::new(State::default()))
}

pub(crate) fn tracking() -> bool {
    capture() || adaptive()
}

pub(crate) enum Access {
    Read,
    Refresh(u64),
    GpuWrite,
    Upload(u64),
    Readback(u64),
}

pub(crate) fn note(id: u64, span: Window, backing: &'static str, access: Access) {
    let mut state = state().lock().unwrap_or_else(|e| e.into_inner());
    let frame = crate::frame::current();
    if state.live.len() >= MAX_ENTRIES && !state.live.contains_key(&id) {
        return;
    }
    let (_, activity) = state.live.entry(id).or_insert((span, Activity::default()));
    activity.last_used = frame;
    activity.backing = backing;
    match access {
        Access::Read => activity.buffer_reads += 1,
        Access::Refresh(bytes) => {
            activity.cpu_refresh += bytes;
            if activity.last_refresh != Some(frame) {
                activity.refresh_frames += 1;
                activity.last_refresh = Some(frame);
            }
        }
        Access::GpuWrite => activity.gpu_writes += 1,
        Access::Upload(bytes) => activity.upload += bytes,
        Access::Readback(bytes) => activity.readback += bytes,
    }
}

pub(crate) fn retire(id: u64) {
    let frame = crate::frame::current();
    let mut state = state().lock().unwrap_or_else(|e| e.into_inner());
    let Some((span, activity)) = state.live.remove(&id) else { return };
    if adaptive() {
        if state.retired.len() >= MAX_ENTRIES {
            state.retired.retain(|_, (at, _)| frame.saturating_sub(*at) <= HISTORY_FRAMES);
        }
        if state.retired.len() < MAX_ENTRIES || state.retired.contains_key(&span) {
            state.retired.insert(span, (frame, choose(activity)));
        }
    }
    drop(state);
    if capture() {
        tracing::debug!(id, bytes = span.1, window_uses = activity.buffer_reads, activity.cpu_refresh,
            activity.gpu_writes, activity.upload, activity.readback, "retired title window usage");
    }
}

pub(crate) fn forget(id: u64) {
    state().lock().unwrap_or_else(|e| e.into_inner()).live.remove(&id);
}

pub(crate) fn placement(span: Window) -> Placement {
    let state = state().lock().unwrap_or_else(|e| e.into_inner());
    state.retired.get(&span).filter(|(at, _)| {
        crate::frame::current().saturating_sub(*at) <= HISTORY_FRAMES
    }).map_or(Placement::Existing, |(_, placement)| *placement)
}

pub(crate) fn pipeline(key: [u8; 16]) {
    let mut state = state().lock().unwrap_or_else(|e| e.into_inner());
    if state.pipelines.len() < MAX_ENTRIES || state.pipelines.contains_key(&key) {
        *state.pipelines.entry(key).or_default() += 1;
    }
}

static FETCH_US: AtomicU64 = AtomicU64::new(0);
static FETCHES: AtomicU64 = AtomicU64::new(0);

pub(crate) fn fetch_wait(started: Option<std::time::Instant>) {
    if let Some(started) = started {
        FETCH_US.fetch_add(started.elapsed().as_micros() as u64, Relaxed);
        FETCHES.fetch_add(1, Relaxed);
    }
}

pub(crate) fn log() {
    if !capture() {
        return;
    }
    let (mut windows, pipelines) = {
        let mut state = state().lock().unwrap_or_else(|e| e.into_inner());
        let windows = state.live.iter().map(|(&id, &(span, activity))| (id, span, activity)).collect::<Vec<_>>();
        (windows, std::mem::take(&mut state.pipelines))
    };
    windows.sort_unstable_by_key(|(_, _, a)| std::cmp::Reverse(a.upload.saturating_add(a.readback).saturating_add(a.cpu_refresh)));
    let us = FETCH_US.swap(0, Relaxed);
    let fetches = FETCHES.swap(0, Relaxed);
    tracing::info!(fetches, fetch_wait_us = us, windows = windows.len(), "resource capture interval");
    for (id, (_, size), a) in windows.into_iter().take(8) {
        tracing::info!(id, size, a.backing, window_uses = a.buffer_reads, a.cpu_refresh, a.gpu_writes, a.upload, a.readback, a.last_used,
            "host buffer usage since allocation");
    }
    let mut pipelines: Vec<_> = pipelines.into_iter().collect();
    pipelines.sort_unstable_by_key(|&(_, uses)| std::cmp::Reverse(uses));
    for (key, uses) in pipelines.into_iter().take(8) {
        tracing::info!(key = %format_args!("{:032x}", u128::from_be_bytes(key)), uses, "pipeline requests in capture interval");
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn placement_needs_repeated_refresh_and_avoids_mapped_shader_writes() {
        assert_eq!(choose(Activity::default()), Placement::Existing);
        let hot = Activity { cpu_refresh: 1 << 20, refresh_frames: 3, ..Activity::default() };
        assert_eq!(choose(hot), Placement::Mapped);
        assert_eq!(choose(Activity { gpu_writes: 1, ..hot }), Placement::Local);
        assert_eq!(choose(Activity { readback: 64, ..hot }), Placement::Local);
        assert_eq!(choose(Activity { refresh_frames: 1, ..hot }), Placement::Existing);
    }
}

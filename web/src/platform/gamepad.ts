// The gamepad: browsers have no events for its buttons and sticks, so it is read once a frame and queued when it changed.

/** Where the browser's standard layout has the engine's buttons (GamepadButton, in its order). */
const ORDER = [0, 1, 2, 3, 4, 5, 8, 9, 10, 11, 12, 15, 13, 14];
const NONE = [9, 0, 0];

let last = NONE.join();

const whole = (value: number) => Math.round(Math.max(-1, Math.min(1, value || 0)) * 32767);

/** The first gamepad with the standard layout as WebEvents reads it (kinds 9 to 12); nothing when it is as it was. */
export function gamepadWords(): number[] {
    let pads: (Gamepad | null)[] = [];
    try { pads = navigator.getGamepads?.() ?? []; } catch { /* a page inside another one may be refused it */ }
    const pad = pads.find(p => p?.connected && p.mapping === 'standard');
    const words = pad ? [
        9, ORDER.reduce((bits, from, i) => bits | (pad.buttons[from]?.pressed ? 1 << i : 0), 0), 1,
        10, whole(pad.axes[0]), whole(-pad.axes[1]),
        11, whole(pad.axes[2]), whole(-pad.axes[3]),
        12, whole(pad.buttons[6]?.value), whole(pad.buttons[7]?.value),
    ] : NONE;
    const now = words.join();
    if (now === last) return [];
    last = now;
    return words;
}

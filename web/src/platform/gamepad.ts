// The gamepad: browsers have no events for its buttons and sticks, so it is read once a frame and queued when it changed.

/** Where the browser's standard layout has the engine's buttons (GamepadButton, in its order). */
const ORDER = [0, 1, 2, 3, 4, 5, 8, 9, 10, 11, 12, 15, 13, 14];

const PLACES = 4;

let last = '';

const whole = (value: number) => Math.round(Math.max(-1, Math.min(1, value || 0)) * 32767);

/** Shakes the gamepad at a place, in a browser that can (Firefox cannot); 0 milliseconds stops it. */
export function rumble(place: number, low: number, high: number, milliseconds: number): void {
    try {
        const motors = navigator.getGamepads?.()[place]?.vibrationActuator;
        const done = milliseconds > 0
            ? motors?.playEffect?.('dual-rumble', { duration: Math.min(5000, milliseconds), strongMagnitude: low, weakMagnitude: high })
            : motors?.reset?.();
        done?.catch?.(() => {});
    } catch { /* refused in a page inside another one */ }
}

/**
 * The gamepads with the standard layout as WebEvents reads them (kinds 9 to 12), each at its place; nothing when they are as they were.
 * The browser keeps a gamepad's index while it is connected.
 */
export function gamepadWords(): number[] {
    let pads: (Gamepad | null)[] = [];
    try { pads = navigator.getGamepads?.() ?? []; } catch { /* a page inside another one may be refused it */ }
    const words = Array.from(pads).slice(0, PLACES).flatMap((pad, place) => pad?.connected && pad.mapping === 'standard' ? [
        9, ORDER.reduce((bits, from, i) => bits | (pad.buttons[from]?.pressed ? 1 << i : 0), 0), 1 + place * 2,
        10, whole(pad.axes[0]), whole(-pad.axes[1]),
        11, whole(pad.axes[2]), whole(-pad.axes[3]),
        12, whole(pad.buttons[6]?.value), whole(pad.buttons[7]?.value),
    ] : []);
    const now = words.join();
    if (now === last) return [];
    last = now;
    return words.length ? words : [9, 0, 0];
}

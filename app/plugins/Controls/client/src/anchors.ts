import type { Target } from './layout'

/** Where each control sits on the drawing (its viewBox, 600 x 420): the end of the line from its entry. */
export const ANCHORS: Record<Target, { x: number; y: number; r: number }> = {
  lt: { x: 138, y: 26, r: 15 }, rt: { x: 462, y: 26, r: 15 },
  lb: { x: 104, y: 50, r: 13 }, rb: { x: 496, y: 50, r: 13 },
  back: { x: 228, y: 124, r: 12 }, start: { x: 372, y: 124, r: 12 },
  ls: { x: 116, y: 124, r: 28 }, rs: { x: 386, y: 224, r: 28 },
  up: { x: 194, y: 184, r: 11 }, down: { x: 194, y: 228, r: 11 }, left: { x: 172, y: 206, r: 11 }, right: { x: 216, y: 206, r: 11 },
  y: { x: 474, y: 98, r: 17 }, x: { x: 440, y: 131, r: 17 }, b: { x: 508, y: 131, r: 17 }, a: { x: 474, y: 164, r: 17 },
}

export const VIEWBOX = { width: 600, height: 420 }

/** The guide button and its ring of four player lights (top left, top right, bottom left, bottom right: players 1 to 4). */
export const GUIDE = { x: 300, y: 112, r: 21, ring: 29 }

/** The arc of player `n`'s light around the guide button. */
export function lightArc(player: number): string {
  // SVG angles (y down): player 1 top left (180-270), 2 top right (270-360), 3 bottom left (90-180), 4 bottom right (0-90).
  const start = [180, 270, 90, 0][player]! + 8
  const end = start + 74
  const point = (deg: number) => {
    const rad = (deg * Math.PI) / 180
    return `${(GUIDE.x + GUIDE.ring * Math.cos(rad)).toFixed(1)} ${(GUIDE.y + GUIDE.ring * Math.sin(rad)).toFixed(1)}`
  }
  return `M ${point(start)} A ${GUIDE.ring} ${GUIDE.ring} 0 0 1 ${point(end)}`
}

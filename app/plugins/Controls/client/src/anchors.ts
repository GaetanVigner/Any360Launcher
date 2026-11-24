import type { Target } from './layout'

/** Where each control sits on the drawing (its viewBox, 600 x 420): the end of the line from its entry. */
export const ANCHORS: Record<Target, { x: number; y: number; r: number }> = {
  lt: { x: 130, y: 30, r: 15 }, rt: { x: 470, y: 30, r: 15 },
  lb: { x: 120, y: 54, r: 12 }, rb: { x: 480, y: 54, r: 12 },
  back: { x: 236, y: 128, r: 12 }, start: { x: 364, y: 128, r: 12 },
  ls: { x: 126, y: 128, r: 28 }, rs: { x: 386, y: 214, r: 28 },
  up: { x: 212, y: 192, r: 11 }, down: { x: 212, y: 236, r: 11 }, left: { x: 190, y: 214, r: 11 }, right: { x: 234, y: 214, r: 11 },
  y: { x: 470, y: 96, r: 17 }, x: { x: 434, y: 130, r: 17 }, b: { x: 506, y: 130, r: 17 }, a: { x: 470, y: 164, r: 17 },
}

export const VIEWBOX = { width: 600, height: 420 }

/** The guide button and its ring of four player lights (top left, top right, bottom left, bottom right: players 1 to 4). */
export const GUIDE = { x: 300, y: 126, r: 21, ring: 29 }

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

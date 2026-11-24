import type { Target } from './layout'

/** Where each control sits on the drawing (its viewBox, 600 x 420): the end of the line from its entry. */
export const ANCHORS: Record<Target, { x: number; y: number; r: number }> = {
  lt: { x: 150, y: 44, r: 20 }, rt: { x: 450, y: 44, r: 20 },
  lb: { x: 165, y: 92, r: 18 }, rb: { x: 435, y: 92, r: 18 },
  back: { x: 258, y: 176, r: 14 }, start: { x: 342, y: 176, r: 14 },
  ls: { x: 178, y: 176, r: 26 }, rs: { x: 368, y: 262, r: 26 },
  up: { x: 232, y: 238, r: 13 }, down: { x: 232, y: 286, r: 13 }, left: { x: 208, y: 262, r: 13 }, right: { x: 256, y: 262, r: 13 },
  y: { x: 424, y: 146, r: 17 }, x: { x: 394, y: 176, r: 17 }, b: { x: 454, y: 176, r: 17 }, a: { x: 424, y: 206, r: 17 },
}

export const VIEWBOX = { width: 600, height: 420 }

import type { ReactElement } from 'react';
import { useEffect, useRef } from 'react';

interface Rgb {
  r: number;
  g: number;
  b: number;
}

interface FieldCell {
  x: number;
  y: number;
  accent: boolean;
  phase: number;
}

interface FieldState {
  cells: FieldCell[];
  width: number;
  height: number;
  pitch: number;
  size: number;
}

interface Palette {
  bg: Rgb;
  line: Rgb;
  accent: Rgb;
}

function parseColor(value: string): Rgb {
  const color = value.trim();

  if (color.startsWith('#')) {
    const hex =
      color.length === 4
        ? `#${color[1]}${color[1]}${color[2]}${color[2]}${color[3]}${color[3]}`
        : color;

    return {
      r: Number.parseInt(hex.slice(1, 3), 16),
      g: Number.parseInt(hex.slice(3, 5), 16),
      b: Number.parseInt(hex.slice(5, 7), 16),
    };
  }

  const parts = color.match(/[\d.]+/g) ?? ['0', '0', '0'];

  return {
    r: Number(parts[0] ?? 0),
    g: Number(parts[1] ?? 0),
    b: Number(parts[2] ?? 0),
  };
}

function mix(a: Rgb, b: Rgb, t: number): Rgb {
  return {
    r: a.r + (b.r - a.r) * t,
    g: a.g + (b.g - a.g) * t,
    b: a.b + (b.b - a.b) * t,
  };
}

function toRgb(color: Rgb): string {
  return `rgb(${Math.round(color.r)},${Math.round(color.g)},${Math.round(color.b)})`;
}

function readPalette(): Palette {
  const styles = getComputedStyle(document.documentElement);
  const read = (name: string): Rgb => parseColor(styles.getPropertyValue(name));

  return {
    bg: read('--gl-bg'),
    line: read('--gl-line-strong'),
    accent: read('--gl-accent'),
  };
}

function seededRandom(seed: number): () => number {
  let state = seed >>> 0 || 1;

  return () => {
    state ^= state << 13;
    state ^= state >>> 17;
    state ^= state << 5;

    return (state >>> 0) / 4294967296;
  };
}

function buildField(width: number, height: number): FieldState {
  const pitch = width < 600 ? 18 : 22;
  const size = Math.round(pitch * 0.45);
  const cols = Math.ceil(width / pitch);
  const rows = Math.ceil(height / pitch);
  const random = seededRandom(42);
  const cells: FieldCell[] = [];

  for (let y = 0; y < rows; y += 1) {
    for (let x = 0; x < cols; x += 1) {
      const dx = Math.abs(x / cols - 0.5) * 2;
      const dy = y / rows;
      const probability =
        Math.max(Math.pow(dx, 2.6) * 0.66, Math.pow(dy, 3.4) * 0.72 * (dx < 0.35 ? 0.55 : 1)) +
        (dx < 0.45 ? 0.004 : 0.012);

      if (random() < probability) {
        cells.push({ x, y, accent: random() < 0.12, phase: random() * 6.28 });
      }
    }
  }

  return { cells, width, height, pitch, size };
}

function prefersReducedMotion(): boolean {
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches;
}

function drawField(
  context: CanvasRenderingContext2D,
  canvas: HTMLCanvasElement,
  field: FieldState,
  time: number,
  twinkle: boolean,
  palette: Palette
): void {
  const dpr = window.devicePixelRatio || 1;
  const width = Math.round(field.width * dpr);
  const height = Math.round(field.height * dpr);

  if (canvas.width !== width || canvas.height !== height) {
    canvas.width = width;
    canvas.height = height;
  }

  context.setTransform(dpr, 0, 0, dpr, 0, 0);
  context.clearRect(0, 0, field.width, field.height);

  const soft = mix(palette.line, palette.bg, 0.15);
  const accent = mix(palette.accent, palette.bg, 0.45);
  const offset = (field.pitch - field.size) / 2;

  for (const cell of field.cells) {
    let color = cell.accent ? accent : soft;

    if (twinkle) {
      const wave = Math.sin(time / 900 + cell.phase * 7);

      if (wave > 0.985) {
        color = mix(palette.accent, palette.bg, 0.15);
      } else if (wave < -0.96) {
        continue;
      }
    }

    context.fillStyle = toRgb(color);
    context.fillRect(
      cell.x * field.pitch + offset,
      cell.y * field.pitch + offset,
      field.size,
      field.size
    );
  }
}

function PixelBackdrop(): ReactElement {
  const canvasRef = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    const context = canvas?.getContext('2d');

    if (!canvas || !context) {
      return;
    }

    const reduced = prefersReducedMotion();
    let field = buildField(window.innerWidth, window.innerHeight);
    let frame = 0;
    let last = 0;

    const render = (time: number): void => {
      if (!last || time - last >= 85) {
        last = time;
        drawField(context, canvas, field, time, !reduced, readPalette());
      }

      if (!reduced) {
        frame = requestAnimationFrame(render);
      }
    };

    const handleResize = (): void => {
      field = buildField(window.innerWidth, window.innerHeight);
      last = 0;

      if (reduced) {
        drawField(context, canvas, field, 0, false, readPalette());
      }
    };

    window.addEventListener('resize', handleResize);

    if (reduced) {
      drawField(context, canvas, field, 0, false, readPalette());
    } else {
      frame = requestAnimationFrame(render);
    }

    return () => {
      window.removeEventListener('resize', handleResize);
      cancelAnimationFrame(frame);
    };
  }, []);

  return <canvas ref={canvasRef} className="gl-field" aria-hidden="true" />;
}

export { PixelBackdrop };

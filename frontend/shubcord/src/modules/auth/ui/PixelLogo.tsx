import type { ReactElement } from 'react';
import { useEffect, useRef } from 'react';

interface Rgb {
  r: number;
  g: number;
  b: number;
}

interface LogoCell {
  x: number;
  y: number;
  tone: number;
  birth: number;
}

interface LogoState {
  cells: LogoCell[];
  cols: number;
  rows: number;
  born: number;
}

interface Glitch {
  index: number;
  kind: number;
  ttl: number;
}

interface Stray {
  x: number;
  y: number;
  dim: number;
}

interface Palette {
  bg: Rgb;
  ink: Rgb;
  accent: Rgb;
  hot: Rgb;
}

function parseColor(value: string): Rgb {
  const color = value.trim();

  if (color.startsWith('#')) {
    const hex =
      color.length === 4
        ? `#${color.charAt(1)}${color.charAt(1)}${color.charAt(2)}${color.charAt(2)}${color.charAt(3)}${color.charAt(3)}`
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
    ink: read('--gl-ink'),
    accent: read('--gl-accent'),
    hot: read('--gl-hot'),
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

function buildLogo(): LogoState | null {
  const fontSize = 16;
  const text = 'SHUBCORD';
  const canvas = document.createElement('canvas');
  const context = canvas.getContext('2d');

  if (!context) {
    return null;
  }

  const font = `${fontSize}px "Press Start 2P", monospace`;

  context.font = font;

  const width = Math.ceil(context.measureText(text).width) + 2;
  const height = Math.ceil(fontSize * 1.5) + 4;

  canvas.width = width;
  canvas.height = height;

  context.font = font;
  context.textBaseline = 'top';
  context.setTransform(1, 0, 0, 1.5, 0, 0);
  context.fillStyle = '#000';
  context.fillText(text, 0, 1);

  const data = context.getImageData(0, 0, width, height).data;
  const points: Array<[number, number]> = [];
  let minX = width;
  let minY = height;
  let maxX = 0;
  let maxY = 0;

  for (let y = 0; y < height; y += 1) {
    for (let x = 0; x < width; x += 1) {
      const alpha = data[(y * width + x) * 4 + 3];

      if (alpha !== undefined && alpha > 127) {
        points.push([x, y]);
        minX = Math.min(minX, x);
        maxX = Math.max(maxX, x);
        minY = Math.min(minY, y);
        maxY = Math.max(maxY, y);
      }
    }
  }

  if (points.length === 0) {
    return null;
  }

  const random = seededRandom(7);
  const cols = maxX - minX + 1;
  const cells = points.map(([x, y]) => {
    const tone = random();

    return {
      x: x - minX,
      y: y - minY,
      tone: tone < 0.035 ? 1 : tone < 0.07 ? -1 : 0,
      birth: random() * 520 + ((x - minX) / cols) * 380,
    };
  });

  return {
    cells,
    cols,
    rows: maxY - minY + 1,
    born: performance.now(),
  };
}

function drawLogo(
  canvas: HTMLCanvasElement,
  logo: LogoState,
  time: number,
  glitches: Glitch[],
  strays: Stray[],
  palette: Palette
): void {
  const context = canvas.getContext('2d');

  if (!context) {
    return;
  }

  const padding = 3;
  const box = canvas.parentElement?.clientWidth || window.innerWidth;
  const cell = Math.max(2, Math.min(7, Math.floor(Math.min(box, 920) / (logo.cols + padding * 2))));
  const dpr = window.devicePixelRatio || 1;
  const width = (logo.cols + padding * 2) * cell;
  const height = (logo.rows + padding * 2) * cell;

  if (canvas.width !== Math.round(width * dpr) || canvas.height !== Math.round(height * dpr)) {
    canvas.width = Math.round(width * dpr);
    canvas.height = Math.round(height * dpr);
    canvas.style.width = `${width}px`;
    canvas.style.height = `${height}px`;
  }

  context.setTransform(dpr, 0, 0, dpr, 0, 0);
  context.clearRect(0, 0, width, height);

  const age = time - logo.born;
  const dim = mix(palette.accent, palette.bg, 0.5);
  const highlights = new Map<number, number>();

  for (const glitch of glitches) {
    highlights.set(glitch.index, glitch.kind);
  }

  logo.cells.forEach((logoCell, index) => {
    if (age < logoCell.birth) {
      return;
    }

    const position = logo.cols === 1 ? 0 : logoCell.x / (logo.cols - 1);
    let color =
      position < 0.42
        ? mix(dim, palette.accent, position / 0.42)
        : mix(palette.accent, palette.hot, (position - 0.42) / 0.58);

    if (logoCell.tone === 1) {
      color = mix(color, palette.ink, 0.35);
    } else if (logoCell.tone === -1) {
      color = mix(color, palette.bg, 0.3);
    }

    const highlight = highlights.get(index);

    if (highlight === 1) {
      color = mix(color, palette.ink, 0.75);
    } else if (highlight === -1) {
      color = mix(color, palette.bg, 0.7);
    }

    context.fillStyle = toRgb(color);
    context.fillRect((logoCell.x + padding) * cell, (logoCell.y + padding) * cell, cell, cell);
  });

  if (age > 600) {
    for (const stray of strays) {
      const position = logo.cols === 1 ? 0 : Math.min(1, Math.max(0, stray.x / (logo.cols - 1)));

      context.fillStyle = toRgb(
        mix(mix(palette.accent, palette.hot, position), palette.bg, stray.dim)
      );
      context.fillRect((stray.x + padding) * cell, (stray.y + padding) * cell, cell, cell);
    }
  }
}

function prefersReducedMotion(): boolean {
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches;
}

function PixelLogo(): ReactElement {
  const canvasRef = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const canvas = canvasRef.current;

    if (!canvas) {
      return;
    }

    const reduced = prefersReducedMotion();
    const logoRef: { current: LogoState | null } = { current: null };
    const glitches: Glitch[] = [];
    const strays: Stray[] = [];
    let frame = 0;
    let last = 0;
    let cancelled = false;

    const tick = (time: number): void => {
      frame = 0;

      const logo = logoRef.current;

      if (!logo) {
        return;
      }

      if (!last || time - last >= 85) {
        last = time;

        if (!reduced) {
          for (let index = glitches.length - 1; index >= 0; index -= 1) {
            const glitch = glitches[index];

            if (!glitch) {
              continue;
            }

            glitch.ttl -= 1;

            if (glitch.ttl <= 0) {
              glitches.splice(index, 1);
            }
          }

          if (time - logo.born > 1000) {
            const count = Math.random() < 0.5 ? 1 : Math.random() < 0.5 ? 2 : 4;

            for (let index = 0; index < count; index += 1) {
              glitches.push({
                index: Math.floor(Math.random() * logo.cells.length),
                kind: Math.random() < 0.7 ? 1 : -1,
                ttl: 1 + Math.floor(Math.random() * 3),
              });
            }
          }

          if (Math.random() < 0.18) {
            for (let index = strays.length - 1; index >= 0; index -= 1) {
              if (Math.random() >= 0.85) {
                strays.splice(index, 1);
              }
            }

            const edge = Math.random() < 0.5;

            strays.push({
              x: Math.floor(Math.random() * (logo.cols + 4)) - 2,
              y: edge
                ? Math.random() < 0.5
                  ? -2
                  : logo.rows + 1
                : Math.floor(Math.random() * logo.rows),
              dim: 0.25 + Math.random() * 0.45,
            });

            if (strays.length > 12) {
              strays.shift();
            }
          }
        }

        drawLogo(
          canvas,
          logo,
          reduced ? Number.MAX_SAFE_INTEGER : time,
          glitches,
          strays,
          readPalette()
        );
      }

      if (!reduced) {
        frame = requestAnimationFrame(tick);
      }
    };

    const handleResize = (): void => {
      last = 0;

      if (reduced && logoRef.current) {
        drawLogo(canvas, logoRef.current, Number.MAX_SAFE_INTEGER, glitches, strays, readPalette());
      }
    };

    const start = async (): Promise<void> => {
      await document.fonts.load('16px "Press Start 2P"').catch(() => undefined);

      if (cancelled) {
        return;
      }

      logoRef.current = buildLogo();

      if (!logoRef.current) {
        return;
      }

      if (reduced) {
        drawLogo(canvas, logoRef.current, Number.MAX_SAFE_INTEGER, glitches, strays, readPalette());
      } else {
        frame = requestAnimationFrame(tick);
      }
    };

    window.addEventListener('resize', handleResize);
    void start();

    return () => {
      cancelled = true;
      window.removeEventListener('resize', handleResize);
      cancelAnimationFrame(frame);
    };
  }, []);

  return <canvas ref={canvasRef} className="gl-logo" role="img" aria-label="Shubcord" />;
}

export { PixelLogo };

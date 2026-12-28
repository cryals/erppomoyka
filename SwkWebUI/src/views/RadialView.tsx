import { useState } from 'react';
import { Button, ButtonGroup } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, protoSpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

interface Option {
  id: number;
  text: string | null;
  color: string;
  fill?: string;
  border?: string;
  hover?: string;
  hoverBorder?: string;
  sprite?: string;
  prototype?: string;
  options?: Option[];
  radius?: number;
}

export interface RadialState {
  options: Option[];
  revision: number;
  radius: number;
  sectors: boolean;
  borders: boolean;
  background: boolean;
}

const pageSize = 12;
const point = (angle: number, radius: number) => [200 + Math.sin(angle) * radius, 200 - Math.cos(angle) * radius];

function sector(angle: number, arc: number, inner: number, outer: number) {
  const a = angle - arc / 2 + 0.008;
  const b = angle + arc / 2 - 0.008;
  const large = b - a > Math.PI ? 1 : 0;
  return [
    'M', ...point(a, outer), 'A', outer, outer, 0, large, 1, ...point(b, outer),
    'L', ...point(b, inner), 'A', inner, inner, 0, large, 0, ...point(a, inner), 'Z',
  ].join(' ');
}

export function RadialView({ data, lang }: { data: RadialState; lang: SwkLang }) {
  const sprites = useSprites();
  const [stack, setStack] = useState([{ options: data.options, radius: data.radius, page: 0 }]);
  const [highlight, setHighlight] = useState<number | null>(null);
  const layer = stack[stack.length - 1];
  const pages = Math.ceil(layer.options.length / pageSize);
  const options = layer.options.slice(layer.page * pageSize, (layer.page + 1) * pageSize);
  const arc = 2 * Math.PI / Math.max(1, options.length);
  const radius = Math.max(95, Math.min(140, layer.radius + options.length * 3));
  const size = Math.min(54, radius * arc * 0.68);
  const navigate = (next: typeof stack) => {
    setHighlight(null);
    setStack(next);
  };
  const page = (offset: number) => navigate([...stack.slice(0, -1), { ...layer, page: layer.page + offset }]);
  const select = (option: Option) => {
    if (option.options) {
      navigate([...stack, { options: option.options, radius: option.radius ?? data.radius, page: 0 }]);
    } else {
      sendAction('select', { revision: data.revision, id: option.id });
    }
  };
  const close = () => sendAction('__close');
  const back = () => stack.length === 1 ? close() : navigate(stack.slice(0, -1));
  const text = options.find(o => o.id === highlight)?.text;

  return (
    <div className="swk-v-wheel" onClick={event => { if (event.target === event.currentTarget) close(); }}>
      <svg viewBox="0 0 400 400" className="swk-v-wheel__disc"
        onClick={event => { if (event.target === event.currentTarget) close(); }}>
        {options.map((option, i) => {
          const angle = arc * i;
          const [x, y] = point(angle, radius);
          const active = option.id === highlight;
          const src = option.sprite && sprites.entities[option.sprite]
            ? entitySpriteUrl(option.sprite, sprites.entities[option.sprite])
            : option.prototype && sprites.protos[option.prototype]
              ? protoSpriteUrl(option.prototype, sprites.protos[option.prototype]) : null;
          const tint = 'tint-' + option.id;
          const color = option.color.slice(1).match(/../g)?.map(c => parseInt(c, 16) / 255) ?? [1, 1, 1, 1];
          const fill = active ? option.hover ?? 'var(--swk-primary-hover)' :
            data.background ? option.fill ?? 'var(--swk-default-bg)' : 'transparent';
          const border = active ? option.hoverBorder ?? 'var(--swk-focus-border)' :
            data.borders ? option.border ?? 'var(--swk-border-strong)' : 'none';
          return (
            <g key={option.id} role="button" tabIndex={0} aria-label={option.text ?? String(i + 1)}
              onMouseEnter={() => setHighlight(option.id)} onMouseLeave={() => setHighlight(null)}
              onFocus={() => setHighlight(option.id)} onBlur={() => setHighlight(null)}
              onClick={() => select(option)}
              onKeyDown={event => {
                if (event.key === 'Enter' || event.key === ' ') {
                  event.preventDefault();
                  if (!event.repeat) select(option);
                }
              }}>
              <title>{option.text}</title>
              {data.sectors ? (
                <path d={sector(angle, arc, radius - 48, radius + 48)} fill={fill} stroke={border} />
              ) : (
                <circle cx={x} cy={y} r={size / 2 + 6} fill={fill} stroke={border} />
              )}
              {src ? (
                <>
                  {option.color !== '#FFFFFFFF' && (
                    <filter id={tint} colorInterpolationFilters="sRGB">
                      <feComponentTransfer>
                        <feFuncR type="linear" slope={color[0]} />
                        <feFuncG type="linear" slope={color[1]} />
                        <feFuncB type="linear" slope={color[2]} />
                        <feFuncA type="linear" slope={color[3]} />
                      </feComponentTransfer>
                    </filter>
                  )}
                  <image href={src} x={x - size / 2} y={y - size / 2} width={size} height={size}
                    filter={option.color !== '#FFFFFFFF' ? 'url(#' + tint + ')' : undefined} />
                </>
              ) : <text x={x} y={y} textAnchor="middle" dominantBaseline="middle">{i + 1}</text>}
              {option.options && <circle cx={x} cy={y + size / 2 + 6} r="3" fill="var(--swk-highlight-border)" />}
            </g>
          );
        })}
      </svg>
      <div className="swk-v-wheel__center">
        <Button size="large" title={tr(lang, stack.length === 1 ? 'radialClose' : 'radialBack')} onClick={back}>
          {stack.length === 1 ? '×' : '↶'}
        </Button>
      </div>
      <div className="swk-v-wheel__footer">
        <span title={text ?? undefined}>{text || (!options.length && tr(lang, 'empty'))}</span>
        {pages > 1 && <ButtonGroup>
          <Button size="small" disabled={!layer.page} onClick={() => page(-1)}>‹</Button>
          <Button size="small" disabled>{layer.page + 1} / {pages}</Button>
          <Button size="small" disabled={layer.page + 1 >= pages} onClick={() => page(1)}>›</Button>
        </ButtonGroup>}
      </div>
    </div>
  );
}

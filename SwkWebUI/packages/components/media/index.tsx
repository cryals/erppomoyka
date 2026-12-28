import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Icon, type SwkIconName } from '../icons';
import { getStaggerStyle, useNavigationDirection } from '../motion';
import { Dotnav, Slidenav } from '../navigation';

// 1. SVG (color-inheriting vector wrapper)
export interface SvgProps {
  viewBox?: string;
  width?: number;
  height?: number;
  color?: string;
  children: ReactNode;
  className?: string;
}

export function Svg({
  viewBox = '0 0 24 24',
  width = 24,
  height = 24,
  color = 'currentColor',
  children,
  className,
}: SvgProps) {
  return (
    <svg
      viewBox={viewBox}
      width={width}
      height={height}
      fill="none"
      stroke={color}
      strokeWidth="1.6"
      className={['swk-svg', className].filter(Boolean).join(' ')}
    >
      {children}
    </svg>
  );
}

// 2. Image
export interface ImageProps {
  src?: string;
  alt: string;
  aspect?: '16-9' | '4-3' | '1-1';
  fit?: 'cover' | 'contain';
  caption?: string;
  fallbackIcon?: SwkIconName;
  className?: string;
}

export function Image({
  src,
  alt,
  aspect = '16-9',
  fit = 'cover',
  caption,
  fallbackIcon = 'image',
  className,
}: ImageProps) {
  const [failed, setFailed] = useState(!src);

  return (
    <figure className={['swk-image', className].filter(Boolean).join(' ')}>
      <div className={['swk-image__frame', `swk-image__frame--${aspect}`].join(' ')}>
        {!failed && src ? (
          <img
            src={src}
            alt={alt}
            loading="lazy"
            style={{ objectFit: fit }}
            onError={() => setFailed(true)}
          />
        ) : (
          <div className="swk-image__fallback">
            <Icon name={fallbackIcon} size={32} />
            <span>{alt}</span>
          </div>
        )}
      </div>
      {caption && <figcaption className="swk-image__caption">{caption}</figcaption>}
    </figure>
  );
}

// 3. Background
export interface BackgroundProps {
  variant?: 'default' | 'muted' | 'primary' | 'secondary' | 'grid';
  children: ReactNode;
  className?: string;
}

export function Background({ variant = 'grid', children, className }: BackgroundProps) {
  return (
    <div className={['swk-bg', `swk-bg--${variant}`, className].filter(Boolean).join(' ')}>
      {children}
    </div>
  );
}

// 4. Cover
export interface CoverProps {
  height?: number;
  children: ReactNode;
  overlay?: ReactNode;
  className?: string;
}

export function Cover({ height = 180, children, overlay, className }: CoverProps) {
  return (
    <div className={['swk-cover', className].filter(Boolean).join(' ')} style={{ height: `${height}px` }}>
      <div className="swk-cover__media">{children}</div>
      {overlay && <div className="swk-cover__overlay">{overlay}</div>}
    </div>
  );
}

// 5. Marker (interactive station map hotspot — single `add` icon smoothly rotates 45deg into × with M3E spring!)
export interface MarkerProps {
  xPercent: number;
  yPercent: number;
  label: string;
  active?: boolean;
  onClick?: () => void;
}

export function Marker({ xPercent, yPercent, label, active = false, onClick }: MarkerProps) {
  return (
    <button
      type="button"
      className={['swk-marker', active && 'is-active'].filter(Boolean).join(' ')}
      style={{ left: `${xPercent}%`, top: `${yPercent}%` }}
      aria-label={label}
      aria-pressed={active}
      title={label}
      onClick={onClick}
    >
      <Icon name="add" size={15} className="swk-marker__icon" />
    </button>
  );
}

// 6. Video (UIkit autoplay modes + M3E tactile controls + live status pulse)
export interface VideoProps {
  src?: string;
  title?: string;
  autoplayMode?: 'always' | 'inview' | 'hover' | 'manual';
  restartOnPause?: boolean;
  muted?: boolean;
  className?: string;
}

export function Video({
  src,
  title = 'CAM-04 · ENGINEERING DECK',
  autoplayMode = 'always',
  restartOnPause = false,
  muted: initialMuted = true,
  className,
}: VideoProps) {
  const [playing, setPlaying] = useState(autoplayMode === 'always' || autoplayMode === 'inview');
  const [muted, setMuted] = useState(initialMuted);
  const [speed, setSpeed] = useState<0.5 | 1 | 2>(1);
  const [progress, setProgress] = useState(28);
  const rootRef = useRef<HTMLDivElement>(null);
  const videoRef = useRef<HTMLVideoElement>(null);
  const trackRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    setPlaying(autoplayMode === 'always' || autoplayMode === 'inview');
  }, [autoplayMode]);

  useEffect(() => {
    if (autoplayMode !== 'inview' || !rootRef.current) return;
    const obs = new IntersectionObserver(
      (entries) => {
        const visible = entries[0]?.isIntersecting ?? false;
        setPlaying(visible);
        if (!visible && restartOnPause) setProgress(0);
      },
      { threshold: 0.4 }
    );
    obs.observe(rootRef.current);
    return () => obs.disconnect();
  }, [autoplayMode, restartOnPause]);

  useEffect(() => {
    if (!playing || src) return;
    const stepMs = Math.max(80, Math.round(250 / speed));
    const id = window.setInterval(() => setProgress((t) => (t + 1) % 101), stepMs);
    return () => window.clearInterval(id);
  }, [playing, src, speed]);

  const togglePlay = () => {
    if (videoRef.current) {
      if (playing) videoRef.current.pause();
      else void videoRef.current.play();
    }
    setPlaying((p) => {
      if (p && restartOnPause) setProgress(0);
      return !p;
    });
  };

  const seekFromClientX = (clientX: number) => {
    if (!trackRef.current) return;
    const rect = trackRef.current.getBoundingClientRect();
    const pct = Math.max(0, Math.min(100, Math.round(((clientX - rect.left) / Math.max(1, rect.width)) * 100)));
    setProgress(pct);
    if (videoRef.current && Number.isFinite(videoRef.current.duration) && videoRef.current.duration > 0) {
      videoRef.current.currentTime = (pct / 100) * videoRef.current.duration;
    }
  };

  const cycleSpeed = () => {
    setSpeed((s) => (s === 1 ? 2 : s === 2 ? 0.5 : 1));
  };

  return (
    <div
      ref={rootRef}
      className={['swk-video', className].filter(Boolean).join(' ')}
      onMouseEnter={autoplayMode === 'hover' ? () => setPlaying(true) : undefined}
      onMouseLeave={
        autoplayMode === 'hover'
          ? () => {
              setPlaying(false);
              if (restartOnPause) setProgress(0);
            }
          : undefined
      }
    >
      <div className="swk-video__viewport" onClick={togglePlay}>
        {src ? (
          <video ref={videoRef} src={src} muted={muted} loop playsInline autoPlay={playing} />
        ) : (
          <div className="swk-video__feed">
            <div className="swk-video__hud">
              <span className="swk-video__cam-id">{title}</span>
              <span className={['swk-video__status', playing ? 'is-live' : 'is-paused'].join(' ')}>
                <span className="swk-video__status-dot" aria-hidden="true" />
                <span>{playing ? 'REC · LIVE' : autoplayMode === 'hover' ? 'HOVER TO PLAY' : 'PAUSED'}</span>
              </span>
            </div>
            <div className="swk-video__center">
              <Icon
                key={playing ? 'live' : 'paused'}
                name={playing ? 'videocam' : 'play_arrow'}
                size={34}
                className="swk-video__center-icon"
              />
              <span className="swk-video__mode-tag">
                mode: {autoplayMode} · {speed}x
              </span>
            </div>
            <div className="swk-video__hud-foot">
              <span>1080p · 60fps</span>
              <span>{muted ? 'AUDIO MUTED' : 'AUDIO ACTIVE'}</span>
            </div>
          </div>
        )}
      </div>
      <div className="swk-video__controls">
        <button type="button" className="swk-video__btn" onClick={togglePlay}>
          <Icon name={playing ? 'pause' : 'play_arrow'} size={16} />
          <span>{playing ? 'Pause' : 'Play'}</span>
        </button>
        <div
          ref={trackRef}
          role="slider"
          aria-label="Video timeline"
          aria-valuemin={0}
          aria-valuemax={100}
          aria-valuenow={progress}
          tabIndex={0}
          className="swk-video__track"
          onPointerDown={(e) => {
            e.currentTarget.setPointerCapture(e.pointerId);
            seekFromClientX(e.clientX);
          }}
          onPointerMove={(e) => {
            if (e.buttons === 1) seekFromClientX(e.clientX);
          }}
        >
          <div className="swk-video__track-fill" style={{ width: `${progress}%` }} />
          <div className="swk-video__track-knob" style={{ left: `${progress}%` }} />
        </div>
        <code className="swk-video__tc">00:{String(Math.floor(progress * 0.6)).padStart(2, '0')}</code>
        <button
          type="button"
          className="swk-video__btn swk-video__btn--compact"
          aria-label="Playback speed"
          onClick={cycleSpeed}
        >
          {speed}x
        </button>
        <button
          type="button"
          className="swk-video__btn swk-video__btn--compact"
          aria-label={muted ? 'Unmute audio' : 'Mute audio'}
          onClick={() => setMuted((m) => !m)}
        >
          <Icon name={muted ? 'volume_off' : 'volume_up'} size={15} />
        </button>
      </div>
    </div>
  );
}

// 7. Slider (multi-item interactive carousel with directional M3E spatial transitions)
export interface SliderCard {
  id: string;
  title: string;
  subtitle: string;
  icon: SwkIconName;
}

export interface SliderProps {
  items: SliderCard[];
  className?: string;
}

export function Slider({ items, className }: SliderProps) {
  const [index, setIndex] = useState(0);
  const visibleCount = 3;
  const maxIndex = Math.max(0, items.length - visibleCount);
  const { direction, stepKey } = useNavigationDirection(index);

  return (
    <div className={['swk-slider', className].filter(Boolean).join(' ')}>
      <div className="swk-slider__row">
        <Slidenav
          direction="prev"
          disabled={index === 0}
          onClick={() => setIndex((i) => Math.max(0, i - 1))}
        />
        <div className="swk-slider__viewport">
          <div
            key={`${index}-${stepKey}`}
            className={[
              'swk-slider__track',
              direction !== 'none' && `swk-slider__track--${direction}`,
            ]
              .filter(Boolean)
              .join(' ')}
          >
            {items.slice(index, index + visibleCount).map((item, cardIdx) => (
              <div
                key={item.id}
                style={getStaggerStyle(cardIdx)}
                className="swk-slider__card"
              >
                <Icon name={item.icon} size={22} className="swk-slider__icon" />
                <strong>{item.title}</strong>
                <span>{item.subtitle}</span>
              </div>
            ))}
          </div>
        </div>
        <Slidenav
          direction="next"
          disabled={index >= maxIndex}
          onClick={() => setIndex((i) => Math.min(maxIndex, i + 1))}
        />
      </div>
      <div className="swk-slider__dots">
        <Dotnav count={maxIndex + 1} activeIndex={index} onChange={setIndex} />
      </div>
    </div>
  );
}

// 8. Slideshow (single-panel interactive showcase with directional M3E spatial slide & tone transition)
export interface SlideshowSlide {
  id: string;
  title: string;
  description: string;
  icon: SwkIconName;
  tone: 'primary' | 'secondary' | 'positive' | 'danger';
}

export interface SlideshowProps {
  slides: SlideshowSlide[];
  autoplay?: boolean;
  className?: string;
}

export function Slideshow({ slides, autoplay = false, className }: SlideshowProps) {
  const [idx, setIdx] = useState(0);
  const { direction, stepKey } = useNavigationDirection(idx);

  useEffect(() => {
    if (!autoplay) return;
    const id = window.setInterval(() => setIdx((i) => (i + 1) % slides.length), 3200);
    return () => window.clearInterval(id);
  }, [autoplay, slides.length]);

  const current = slides[idx];

  return (
    <div className={['swk-slideshow', className].filter(Boolean).join(' ')}>
      <div className={['swk-slideshow__frame', `swk-slideshow__frame--${current.tone}`].join(' ')}>
        <Slidenav
          direction="prev"
          onClick={() => setIdx((i) => (i - 1 + slides.length) % slides.length)}
        />
        <div
          key={`${current.id}-${stepKey}`}
          className={[
            'swk-slideshow__content',
            direction !== 'none' && `swk-slideshow__content--${direction}`,
          ]
            .filter(Boolean)
            .join(' ')}
        >
          <Icon name={current.icon} size={34} />
          <h4>{current.title}</h4>
          <p>{current.description}</p>
        </div>
        <Slidenav
          direction="next"
          onClick={() => setIdx((i) => (i + 1) % slides.length)}
        />
      </div>
      <div className="swk-slideshow__footer">
        <Dotnav count={slides.length} activeIndex={idx} onChange={setIdx} />
      </div>
    </div>
  );
}

// 9. Animation (Material Design 3 Expressive Motion Physics presets: Spatial vs Effects + Fast/Default/Slow)
export type SwkAnimationType =
  | 'spring-pop'
  | 'fade'
  | 'scale-up'
  | 'scale-down'
  | 'slide-top'
  | 'slide-bottom'
  | 'slide-left'
  | 'slide-right'
  | 'shake';

export interface AnimationProps {
  type: SwkAnimationType;
  speed?: 'fast' | 'default' | 'slow';
  playKey?: number;
  children: ReactNode;
  className?: string;
}

export function Animation({
  type,
  speed = 'default',
  playKey = 0,
  children,
  className,
}: AnimationProps) {
  return (
    <div
      key={playKey}
      className={['swk-anim', `swk-anim--${type}`, `swk-anim--speed-${speed}`, className]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </div>
  );
}

// 10. Transition (hover-driven state reveal)
export interface TransitionProps {
  effect?: 'fade' | 'scale-up' | 'slide-bottom' | 'slide-top';
  overlay: ReactNode;
  children: ReactNode;
  className?: string;
}

export function Transition({ effect = 'slide-bottom', overlay, children, className }: TransitionProps) {
  return (
    <div className={['swk-transition', `swk-transition--${effect}`, className].filter(Boolean).join(' ')}>
      <div className="swk-transition__base">{children}</div>
      <div className="swk-transition__overlay">{overlay}</div>
    </div>
  );
}

// 11. Scroll (smooth scroll trigger within a target container)
export interface ScrollTriggerProps {
  targetId: string;
  label: string;
  className?: string;
}

export function ScrollTrigger({ targetId, label, className }: ScrollTriggerProps) {
  const handleScroll = () => {
    const el = document.getElementById(targetId);
    el?.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  };
  return (
    <button
      type="button"
      className={['swk-btn', 'swk-btn--default', 'swk-btn--small', className].filter(Boolean).join(' ')}
      onClick={handleScroll}
    >
      <Icon name="arrow_downward" size={14} className="swk-btn__icon" />
      <span>{label}</span>
    </button>
  );
}

// 12. Scrollspy (real IntersectionObserver reveal inside scrollable viewport)
export interface ScrollspyProps {
  sections: { id: string; title: string; body: string }[];
  className?: string;
}

export function Scrollspy({ sections, className }: ScrollspyProps) {
  const containerRef = useRef<HTMLDivElement>(null);
  const [activeId, setActiveId] = useState(sections[0]?.id ?? '');

  useEffect(() => {
    const root = containerRef.current;
    if (!root) return;
    const nodes = root.querySelectorAll<HTMLElement>('[data-spy-id]');
    const observer = new IntersectionObserver(
      (entries) => {
        for (const entry of entries) {
          if (entry.isIntersecting) {
            const id = entry.target.getAttribute('data-spy-id');
            if (id) setActiveId(id);
          }
        }
      },
      { root, threshold: 0.6 }
    );
    nodes.forEach((n) => observer.observe(n));
    return () => observer.disconnect();
  }, [sections]);

  return (
    <div className={['swk-scrollspy', className].filter(Boolean).join(' ')}>
      <div className="swk-scrollspy__nav">
        {sections.map((s) => (
          <button
            key={s.id}
            type="button"
            className={['swk-scrollspy__pill', activeId === s.id && 'is-active']
              .filter(Boolean)
              .join(' ')}
            onClick={() => {
              const el = containerRef.current?.querySelector(`[data-spy-id="${s.id}"]`);
              el?.scrollIntoView({ behavior: 'smooth', block: 'start' });
            }}
          >
            {s.title}
          </button>
        ))}
      </div>
      <div ref={containerRef} className="swk-scrollspy__viewport">
        {sections.map((s) => (
          <div
            key={s.id}
            data-spy-id={s.id}
            className={['swk-scrollspy__section', activeId === s.id && 'is-visible']
              .filter(Boolean)
              .join(' ')}
          >
            <strong>{s.title}</strong>
            <p>{s.body}</p>
          </div>
        ))}
      </div>
    </div>
  );
}

// 13. Parallax (scroll-linked depth offset inside interactive viewport)
export interface ParallaxProps {
  title?: string;
  subtitle?: string;
  className?: string;
}

export function Parallax({
  title = 'SECTOR 07 · ORBITAL ARRAY',
  subtitle = 'Scroll this container to observe parallax depth shift',
  className,
}: ParallaxProps) {
  const [progress, setProgress] = useState(0);

  return (
    <div
      className={['swk-parallax', className].filter(Boolean).join(' ')}
      onScroll={(e) => {
        const el = e.currentTarget;
        const max = Math.max(1, el.scrollHeight - el.clientHeight);
        setProgress(el.scrollTop / max);
      }}
    >
      <div className="swk-parallax__spacer">
        <div
          className="swk-parallax__stage"
          style={{
            backgroundPositionY: `${progress * 48}px`,
          }}
        >
          <div
            className="swk-parallax__content"
            style={{
              transform: `translateY(${(progress - 0.5) * -36}px) scale(${1 + progress * 0.06})`,
              opacity: 1 - progress * 0.25,
            }}
          >
            <strong>{title}</strong>
            <span>{subtitle}</span>
            <code>offset: {Math.round(progress * 100)}%</code>
          </div>
        </div>
      </div>
    </div>
  );
}

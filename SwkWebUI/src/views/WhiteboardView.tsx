import { Button, ButtonGroup } from '@swk/components';
import { assetUrl, sendAction } from '../bridge';
import { InkPicker, type InkState } from './InkPicker';

export interface WhiteboardState {
  resolution: string;
  mode: string;
  wipe: string;
  editable: boolean;
  grid: boolean;
  gridLabel: string;
  picker: boolean;
  colorLabel: string;
  tool: number;
  tools: { label: string }[];
  swatches: { label: string; color: string }[];
  ink: InkState;
}

export function WhiteboardView({ data }: { data: WhiteboardState }) {
  return (
    <div className="swk-stack">
      <span className="swk-panel__title">{data.resolution}</span>
      <ButtonGroup orientation="vertical" fullWidth>
        {data.tools.map(({ label }, index) => (
          <Button key={index} selected={data.tool === index} disabled={!data.editable}
            onClick={() => sendAction('tool', { index })}>
            <img width={16} height={16} alt="" style={{ verticalAlign: 'middle' }}
              src={assetUrl('/Textures/_Arcane/Interface/Paint/' + ['brush', 'eraser', 'picker'][index] + '.svg.192dpi.png')} />
            {' '}{label}
          </Button>
        ))}
      </ButtonGroup>
      <span className="swk-item__sub">{data.mode}</span>
      <ButtonGroup fullWidth>
        <Button selected={data.grid} onClick={() => sendAction('grid')}>{data.gridLabel}</Button>
        <Button selected={data.picker} disabled={!data.editable} onClick={() => sendAction('picker')}>{data.colorLabel}</Button>
      </ButtonGroup>
      <ButtonGroup fullWidth>
        {data.swatches.map(({ label, color }, index) => (
          <Button size="small" key={color} title={label} disabled={!data.editable}
            selected={color.toUpperCase() === data.ink.color} onClick={() => sendAction('swatch', { index })}>
            <span style={{ display: 'block', width: 18, height: 16, background: color }} />
          </Button>
        ))}
      </ButtonGroup>
      {data.editable && data.picker && <InkPicker ink={data.ink} />}
      <span className="swk-item__sub">{data.wipe}</span>
    </div>
  );
}

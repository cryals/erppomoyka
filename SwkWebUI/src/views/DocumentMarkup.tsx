import type { CSSProperties, ReactNode } from 'react';

export type Mark = { text?: string; kind?: string; closing?: boolean; color?: string; level?: number; field?: number };

export function DocumentMarkup({ marks, renderField }: {
  marks: Mark[];
  renderField?: (node: Mark, index: number) => ReactNode;
}) {
  const nodes: ReactNode[] = [];
  const styles: Record<string, CSSProperties[]> = {};
  const stack: Record<string, CSSProperties> = {
    bold: { fontWeight: 'bold' },
    italic: { fontStyle: 'italic' },
    bolditalic: { fontStyle: 'italic', fontWeight: 'bold' },
    mono: { fontFamily: 'monospace' },
  };
  marks.forEach((node, i) => {
    const { kind } = node;
    if (!kind) {
      const current = Object.values(styles).map(list => list[list.length - 1]);
      nodes.push(<span key={i} style={Object.assign({}, ...current)}>{node.text}</span>);
      return;
    }
    if (kind === 'check' || kind === 'form' || kind === 'signature') {
      nodes.push(renderField?.(node, i));
    } else if (kind === 'bullet') {
      if (!node.closing) nodes.push('• ');
    } else {
      const list = styles[kind] ??= [];
      if (node.closing) list.pop();
      else if (kind === 'color') list.push({ color: node.color });
      else if (kind === 'head') list.push({ fontSize: Math.max(14, 26 - (node.level ?? 1) * 2), fontWeight: 'bold' });
      else list.push(stack[kind] ?? {});
    }
  });
  return <div style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{nodes}</div>;
}

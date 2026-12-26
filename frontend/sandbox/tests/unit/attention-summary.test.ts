import { describe, expect, it } from 'vitest';
import { ResidueSchema } from '@/lib/api/schemas';
import { buildAttentionItems, isLedgerAttentionClear } from '@/lib/attention-summary';

const emptyLedgers = { restarts: [], cleanup: [], deadLetters: [], residue: [] };
const residue = (pluginId: string, status: string, staleBackup = false) =>
  ResidueSchema.parse({ pluginId, status, staleBackup });

describe('台账空态判定', () => {
  it('四个台账都为空时无待处理项', () => {
    expect(isLedgerAttentionClear(emptyLedgers)).toBe(true);
    expect(buildAttentionItems(emptyLedgers)).toHaveLength(0);
  });

  it('clean 与 no-load-context 都不构成待处理项', () => {
    const ledgers = {
      ...emptyLedgers,
      residue: [residue('a', 'clean'), residue('b', 'no-load-context')],
    };
    expect(isLedgerAttentionClear(ledgers)).toBe(true);
    expect(buildAttentionItems(ledgers)).toHaveLength(0);
  });

  it('旧版本备份或异常残留仍需要关注', () => {
    const ledgers = {
      ...emptyLedgers,
      residue: [residue('a', 'clean', true), residue('b', 'leak-suspected')],
    };
    expect(isLedgerAttentionClear(ledgers)).toBe(false);
    expect(buildAttentionItems(ledgers)).toHaveLength(2);
  });
});

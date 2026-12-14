import { describe, expect, it } from 'vitest';
import { AlertTriangle, PackageX, RotateCcw, Trash2 } from 'lucide-react';
import {
  attentionIconTone,
  attentionPresentation,
  attentionSeverity,
  residuePresentation,
  restartReasonPresentation,
} from '@/lib/attention-presentation';

describe('待处理条目的唯一呈现映射', () => {
  it('健康失败按状态给出健康命名空间的文案键、语气与健康详情动作', () => {
    const unhealthy = attentionPresentation('health', 'unhealthy');
    expect(unhealthy.labelKey).toBe('healthFailure');
    expect(unhealthy.statusKey).toBe('unhealthy');
    expect(unhealthy.statusNamespace).toBe('status');
    expect(unhealthy.tone).toBe('error');
    expect(unhealthy.icon).toBe(AlertTriangle);
    expect(unhealthy.action).toBe('open-health');
    expect(unhealthy.restartable).toBe(false);
    expect(unhealthy.nextStepKey).toBe('nextHealth');

    const degraded = attentionPresentation('health', 'degraded');
    expect(degraded.statusKey).toBe('degraded');
    expect(degraded.tone).toBe('warning');

    const unknown = attentionPresentation('health', 'not-a-real-status');
    expect(unknown.statusKey).toBe('unknown');
    expect(unknown.tone).toBe('neutral');
  });

  it('残留状态按后端语义给出标签、说明、下一步与语气', () => {
    const clean = attentionPresentation('residue', 'clean');
    expect(clean.labelKey).toBe('residue');
    expect(clean.statusKey).toBe('statusClean');
    expect(clean.noteKey).toBe('residueMeaningClean');
    expect(clean.nextStepKey).toBe('nextResidueClean');
    expect(clean.tone).toBe('success');
    expect(clean.action).toBe('open-residue');
    expect(clean.icon).toBe(PackageX);

    const noLoadContext = attentionPresentation('residue', 'no-load-context');
    expect(noLoadContext.statusKey).toBe('statusNoLoadContext');
    expect(noLoadContext.noteKey).toBe('residueMeaningNoLoadContext');
    expect(noLoadContext.nextStepKey).toBe('nextResidueNoLoadContext');
    expect(noLoadContext.tone).toBe('neutral');

    const restartPending = attentionPresentation('residue', 'restart-pending');
    expect(restartPending.statusKey).toBe('statusRestartPending');
    expect(restartPending.nextStepKey).toBe('nextResidueRestartPending');
    expect(restartPending.tone).toBe('warning');

    const leak = attentionPresentation('residue', 'leak-suspected');
    expect(leak.statusKey).toBe('statusLeakSuspected');
    expect(leak.noteKey).toBe('residueMeaningLeakSuspected');
    expect(leak.nextStepKey).toBe('nextResidueLeak');
    expect(leak.tone).toBe('error');

    const staleBackup = attentionPresentation('residue', 'stale-backup');
    expect(staleBackup.statusKey).toBe('staleBackup');
    expect(staleBackup.noteKey).toBe('staleBackupHint');
    expect(staleBackup.nextStepKey).toBe('nextResidueStaleBackup');
    expect(staleBackup.tone).toBe('warning');
  });

  it('未知残留状态落到未知标签，不返回空文案键', () => {
    const unknown = attentionPresentation('residue', 'surprise');
    expect(unknown.statusKey).toBe('statusUnknown');
    expect(unknown.noteKey).toBe('residueMeaningUnknown');
    expect(unknown.nextStepKey).toBe('nextResidueUnknown');
    expect(unknown.tone).toBe('warning');
  });

  it('待重启按原因给出文案键与重启下一步，动作是插件待处理页', () => {
    for (const [reason, key, nextKey] of [
      ['unload', 'reasonUnload', 'nextRestartUnload'],
      ['disable', 'reasonDisable', 'nextRestartDisable'],
      ['upgrade', 'reasonUpgrade', 'nextRestartUpgrade'],
      ['contract', 'reasonContract', 'nextRestartContract'],
    ] as const) {
      const presentation = attentionPresentation('pending-restart', reason, reason);
      expect(presentation.labelKey).toBe('pendingRestart');
      expect(presentation.statusKey).toBe(key);
      expect(presentation.statusNamespace).toBe('plugins.attention');
      expect(presentation.nextStepKey).toBe(nextKey);
      expect(presentation.tone).toBe('warning');
      expect(presentation.action).toBe('view-pending');
      expect(presentation.restartable).toBe(true);
      expect(presentation.icon).toBe(RotateCcw);
    }

    const withoutStatus = attentionPresentation('pending-restart', null, 'upgrade');
    expect(withoutStatus.statusKey).toBe('reasonUpgrade');
    const unknownReason = attentionPresentation('pending-restart', 'surprise', 'surprise');
    expect(unknownReason.statusKey).toBe('reasonUnknown');
    expect(unknownReason.nextStepKey).toBe('nextRestartUnknown');
  });

  it('待清理与死信给出下一步，死信语气最高', () => {
    const cleanup = attentionPresentation('pending-cleanup', null);
    expect(cleanup.labelKey).toBe('pendingCleanup');
    expect(cleanup.statusKey).toBeNull();
    expect(cleanup.statusNamespace).toBeNull();
    expect(cleanup.noteKey).toBeNull();
    expect(cleanup.nextStepKey).toBe('nextCleanup');
    expect(cleanup.tone).toBe('neutral');
    expect(cleanup.action).toBe('view-pending');
    expect(cleanup.restartable).toBe(false);
    expect(cleanup.icon).toBe(Trash2);

    const blocked = attentionPresentation('cleanup-blocked', null);
    expect(blocked.labelKey).toBe('cleanupBlocked');
    expect(blocked.noteKey).toBe('cleanupBlockedHint');
    expect(blocked.nextStepKey).toBe('nextCleanupBlocked');
    expect(blocked.tone).toBe('error');
    expect(blocked.restartable).toBe(false);
  });
});

describe('残留状态的呈现语义', () => {
  it('clean 附带“宿主报告已回收”的说明键，不宣称零残留', () => {
    const clean = residuePresentation('clean', false);
    expect(clean.labelKey).toBe('statusClean');
    expect(clean.noteKey).toBe('residueMeaningClean');
    expect(clean.nextStepKey).toBe('nextResidueClean');
    expect(clean.tone).toBe('success');
  });

  it('clean 且留有旧版本副本时按待清理标签提示', () => {
    const staleBackup = residuePresentation('clean', true);
    expect(staleBackup.labelKey).toBe('staleBackup');
    expect(staleBackup.noteKey).toBe('staleBackupHint');
    expect(staleBackup.nextStepKey).toBe('nextResidueStaleBackup');
    expect(staleBackup.tone).toBe('warning');
  });

  it('no-load-context 是“不适用回收判定”，不按干净处理', () => {
    const presentation = residuePresentation('no-load-context', false);
    expect(presentation.labelKey).toBe('statusNoLoadContext');
    expect(presentation.noteKey).toBe('residueMeaningNoLoadContext');
    expect(presentation.tone).toBe('neutral');
  });

  it('restart-pending 与 leak-suspected 都需要重启收尾，泄漏级最高', () => {
    expect(residuePresentation('restart-pending', false)).toMatchObject({
      labelKey: 'statusRestartPending',
      tone: 'warning',
    });
    expect(residuePresentation('leak-suspected', false)).toMatchObject({
      labelKey: 'statusLeakSuspected',
      tone: 'error',
    });
  });

  it('unknown 残留按待确认警告呈现', () => {
    expect(residuePresentation('unknown', false)).toMatchObject({
      labelKey: 'statusUnknown',
      noteKey: 'residueMeaningUnknown',
      nextStepKey: 'nextResidueUnknown',
      tone: 'warning',
    });
  });

  it('待重启原因映射到标签与下一步，未知原因有兜底', () => {
    expect(restartReasonPresentation('upgrade')).toEqual({
      labelKey: 'reasonUpgrade',
      nextStepKey: 'nextRestartUpgrade',
    });
    expect(restartReasonPresentation('unload')).toEqual({ labelKey: 'reasonUnload', nextStepKey: 'nextRestartUnload' });
    expect(restartReasonPresentation('surprise')).toEqual({
      labelKey: 'reasonUnknown',
      nextStepKey: 'nextRestartUnknown',
    });
  });
});

describe('严重度与图标语气', () => {
  it('严重度固定为：清理已放弃 > 泄漏疑似 > 待重启 > 待清理 > 健康失败', () => {
    expect(attentionSeverity('cleanup-blocked', null)).toBe(1);
    expect(attentionSeverity('residue', 'leak-suspected')).toBe(2);
    expect(attentionSeverity('pending-restart', 'upgrade')).toBe(3);
    expect(attentionSeverity('pending-cleanup', null)).toBe(4);
    expect(attentionSeverity('health', 'unhealthy')).toBe(5);
    expect(attentionSeverity('health', 'degraded')).toBe(5);
    expect(attentionSeverity('residue', 'restart-pending')).toBe(6);
    expect(attentionSeverity('residue', 'stale-backup')).toBe(6);
  });

  it('中性状态点语气映射到次要图标色，其余语气原样保留', () => {
    expect(attentionIconTone('neutral')).toBe('secondary');
    expect(attentionIconTone('error')).toBe('error');
    expect(attentionIconTone('warning')).toBe('warning');
    expect(attentionIconTone('success')).toBe('success');
    expect(attentionIconTone('accent')).toBe('accent');
  });
});

'use client';

import { useTranslations } from 'next-intl';
import { StatusLabel } from '@/components/common/StatusLabel';
import type { DotTone } from '@/lib/status-tone';

/** 已知审计结果类型 */
type KnownOutcome = 'Succeeded' | 'Denied' | 'Faulted';

/** 审计结果对应的状态语气 */
const OUTCOME_TONES: Record<KnownOutcome, DotTone> = {
  Succeeded: 'success',
  Denied: 'warning',
  Faulted: 'error',
};

/** 是否为已知审计结果 */
function isKnownOutcome(outcome: string): outcome is KnownOutcome {
  return outcome === 'Succeeded' || outcome === 'Denied' || outcome === 'Faulted';
}

/** 审计结果标签属性 */
export interface AuditOutcomeBadgeProps {
  /** 宿主返回的审计结果原文 */
  outcome: string;
  /** 响应状态码 */
  statusCode?: number;
}

/** 审计结果标签 */
export function AuditOutcomeBadge({ outcome, statusCode }: AuditOutcomeBadgeProps) {
  const t = useTranslations('plugins.audits');
  if (isKnownOutcome(outcome)) {
    const label =
      outcome === 'Succeeded' ? t('outcomeSucceeded') : outcome === 'Denied' ? t('outcomeDenied') : t('outcomeFaulted');
    return <StatusLabel label={label} tone={OUTCOME_TONES[outcome]} />;
  }
  if (outcome === 'Accepted' || statusCode === 202) {
    return <StatusLabel label={t('outcomeAccepted')} tone="neutral" />;
  }
  return <StatusLabel label={t('outcomeUnknown')} tone="neutral" />;
}

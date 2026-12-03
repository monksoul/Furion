'use client';

import { useTranslations } from 'next-intl';
import { Badge } from '@astryxdesign/core/Badge';

/** 审计结果对应的徽标语气 */
const OUTCOME_VARIANTS = {
  Succeeded: 'success',
  Denied: 'warning',
  Faulted: 'error'
} as const;

/** 已知审计结果类型 */
type KnownOutcome = keyof typeof OUTCOME_VARIANTS;

/** 是否为已知审计结果 */
function isKnownOutcome(outcome: string): outcome is KnownOutcome {
  return outcome === 'Succeeded' || outcome === 'Denied' || outcome === 'Faulted';
}

/** 审计结果徽标属性 */
export interface AuditOutcomeBadgeProps {
  /** 宿主返回的审计结果原文 */
  outcome: string;
  /** 响应状态码；202 为已受理 */
  statusCode?: number;
}

/** 审计结果徽标，未知结果显示为未识别 */
export function AuditOutcomeBadge({ outcome, statusCode }: AuditOutcomeBadgeProps) {
  const t = useTranslations('plugins.audits');
  if (statusCode === 202) return <Badge variant="neutral" label={t('outcomeAccepted')} />;
  if (!isKnownOutcome(outcome)) return <Badge variant="neutral" label={t('outcomeUnknown')} />;
  const label = outcome === 'Succeeded'
    ? t('outcomeSucceeded')
    : outcome === 'Denied'
      ? t('outcomeDenied')
      : t('outcomeFaulted');
  return <Badge variant={OUTCOME_VARIANTS[outcome]} label={label} />;
}

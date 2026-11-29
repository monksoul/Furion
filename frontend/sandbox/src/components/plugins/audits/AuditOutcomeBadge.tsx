'use client';

import { useTranslations } from 'next-intl';
import { Badge } from '@astryxdesign/core/Badge';

/** 宿主审计结果对应的徽标语气。 */
const OUTCOME_VARIANTS = {
  Succeeded: 'success',
  Denied: 'warning',
  Faulted: 'error'
} as const;

/** 已知审计结果。 */
type KnownOutcome = keyof typeof OUTCOME_VARIANTS;

/** 判断宿主结果是否在已知语义内。 */
function isKnownOutcome(outcome: string): outcome is KnownOutcome {
  return outcome === 'Succeeded' || outcome === 'Denied' || outcome === 'Faulted';
}

/** 审计结果徽标属性。 */
export interface AuditOutcomeBadgeProps {
  /** 宿主返回的审计结果原文。 */
  outcome: string;
}

/**
 * 审计结果徽标
 *
 * 把宿主的 Succeeded/Denied/Faulted 本地化为语义状态；未知取值单列为未识别，
 * 不把英文原名直接渲染给用户。
 */
export function AuditOutcomeBadge({ outcome }: AuditOutcomeBadgeProps) {
  const t = useTranslations('plugins.audits');
  if (!isKnownOutcome(outcome)) return <Badge variant="neutral" label={t('outcomeUnknown')} />;
  const label = outcome === 'Succeeded'
    ? t('outcomeSucceeded')
    : outcome === 'Denied'
      ? t('outcomeDenied')
      : t('outcomeFaulted');
  return <Badge variant={OUTCOME_VARIANTS[outcome]} label={label} />;
}

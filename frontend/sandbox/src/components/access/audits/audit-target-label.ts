import { auditTargetDisplayName } from '@/lib/observability';

/** 目标展示文案 */
export interface AuditTargetLabels {
  /** 用户目标 */
  user: (id: string) => string;
  /** 角色目标 */
  role: (id: string) => string;
}

/** 审计目标展示文本 */
export function auditTargetLabel(
  action: string,
  target: string | null | undefined,
  names: ReadonlyMap<string, string> | undefined,
  hostLabel: string,
  labels: AuditTargetLabels,
): string {
  if (typeof target === 'string' && target.length > 0 && action.startsWith('Access.')) {
    if (action.includes('User')) return labels.user(target);
    if (action.includes('Role')) return labels.role(target);
  }

  return auditTargetDisplayName(action, target, names, hostLabel);
}

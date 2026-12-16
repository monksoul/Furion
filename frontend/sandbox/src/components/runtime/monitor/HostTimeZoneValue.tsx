'use client';

import { useTranslations } from 'next-intl';
import type { HostTimeZone } from '@/lib/api/schemas';

/** 时区展示属性 */
export interface HostTimeZoneValueProps {
  /** 时区数据 */
  zone: HostTimeZone;
}

/** 时区展示值 */
export function HostTimeZoneValue({ zone }: HostTimeZoneValueProps) {
  const t = useTranslations('hostMonitor');
  return <>{t('timeZoneValue', { id: zone.id, name: zone.displayName, offset: zone.utcOffset })}</>;
}

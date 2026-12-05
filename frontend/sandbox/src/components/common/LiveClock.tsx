'use client';

import { useEffect, useMemo, useState } from 'react';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { formatCalendarDate, formatClockTime } from '@/lib/format';
import { useDesktop } from '@/lib/media';

/** 实时时钟属性 */
export interface LiveClockProps {
  /** 当前语言 */
  locale: string;
}

/** 实时日期与时间 */
export function LiveClock({ locale }: LiveClockProps) {
  const desktop = useDesktop(false);
  const [now, setNow] = useState<Date | null>(null);
  const formatters = useMemo(
    () => ({
      date: (value: Date) => formatCalendarDate(value, locale),
      time: (value: Date) => formatClockTime(value, locale),
    }),
    [locale],
  );

  useEffect(() => {
    const update = (): void => setNow(new Date());
    update();
    const timer = window.setInterval(update, 1000);
    return () => window.clearInterval(timer);
  }, []);

  if (!desktop || now === null) return null;

  return (
    <VStack gap={0.5} hAlign="end">
      <Text type="supporting" color="secondary" textWrap="nowrap">
        {formatters.date(now)}
      </Text>
      <Text type="large" weight="medium" hasTabularNumbers>
        {formatters.time(now)}
      </Text>
    </VStack>
  );
}

'use client';

import { useTranslations } from 'next-intl';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { Kbd } from '@astryxdesign/core/Kbd';
import { AppDialog } from '@/components/common/AppDialog';
import { useUi } from '@/stores/ui';

/** 快捷键条目 */
const SHORTCUTS = [
  ['palette', ['mod+k']],
  ['search', ['/']],
  ['help', ['?']],
  ['close', ['escape']],
  ['overview', ['g', 'o']],
  ['plugins', ['g', 'p']],
  ['runtime', ['g', 'r']],
  ['observe', ['g', 'e']],
] as const;

/** 键盘快捷键参考对话框 */
export function ShortcutsDialog() {
  const t = useTranslations('shortcuts');
  const open = useUi((state) => state.shortcutsOpen);
  const setOpen = useUi((state) => state.setShortcutsOpen);
  return (
    <AppDialog isOpen={open} onOpenChange={setOpen} title={t('title')} subtitle={t('subtitle')} size="form">
      <VStack gap={3}>
        <List hasDividers edge="flush">
          {SHORTCUTS.map(([key, keys]) => (
            <ListItem
              key={key}
              label={t(key)}
              endContent={
                <HStack gap={1} vAlign="center">
                  {keys.map((value, index) => (
                    <HStack key={value + index} gap={1} vAlign="center">
                      {index > 0 ? (
                        <Text type="supporting" color="secondary">
                          {t('then')}
                        </Text>
                      ) : null}
                      <Kbd keys={value} />
                    </HStack>
                  ))}
                </HStack>
              }
            />
          ))}
        </List>
        <Text type="supporting" color="secondary">
          {t('chordHint')}
        </Text>
      </VStack>
    </AppDialog>
  );
}

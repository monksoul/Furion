'use client';

import { useEffect, useMemo, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { Divider } from '@astryxdesign/core/Divider';
import { HStack } from '@astryxdesign/core/HStack';
import { StackItem } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { grantsPermission } from '@/lib/authz';
import { mergeGroupDraft } from '@/components/access/permission-draft';
import { permissionNameKey } from '@/lib/permission-names';
import type { AccessPermission } from '@/lib/api/schemas';

/** 一个插件的权限分组 */
interface PermissionGroup {
  /** 归属插件标识 */
  pluginId: string;
  /** 该插件声明的权限 */
  entries: AccessPermission[];
}

/** 按插件分组并按插件标识排序 */
function groupByPlugin(entries: readonly AccessPermission[]): PermissionGroup[] {
  const buckets = new Map<string, AccessPermission[]>();
  for (const entry of entries) {
    const bucket = buckets.get(entry.pluginId);
    if (bucket === undefined) buckets.set(entry.pluginId, [entry]);
    else bucket.push(entry);
  }
  return Array.from(buckets.entries())
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([pluginId, group]) => ({ pluginId, entries: group }));
}

/** 权限分配对话框属性 */
export interface AccessPermissionsDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 标题 */
  title: string;
  /** 角色是否受保护 */
  isProtected: boolean;
  /** 权限目录 */
  entries: AccessPermission[];
  /** 已授予权限码 */
  granted: string[];
  /** 读取中 */
  isLoading: boolean;
  /** 读取错误 */
  error: unknown;
  /** 重新读取回调 */
  onRetry?: () => void;
  /** 重试请求是否进行中 */
  isRetrying?: boolean;
  /** 保存中 */
  isSaving: boolean;
  /** 保存错误 */
  saveError: unknown;
  /** 保存回调 */
  onSave: (codes: string[]) => void;
}

/** 按插件分组的权限分配对话框 */
export function AccessPermissionsDialog({
  isOpen,
  onOpenChange,
  title,
  isProtected,
  entries,
  granted,
  isLoading,
  error,
  onRetry,
  isRetrying = false,
  isSaving,
  saveError,
  onSave,
}: AccessPermissionsDialogProps) {
  const t = useTranslations('access');
  const common = useTranslations('common');
  const accountT = useTranslations('account');
  const [draft, setDraft] = useState<string[]>([]);

  const catalogCodes = useMemo(() => entries.map((entry) => entry.code), [entries]);
  const covered = useMemo(
    () =>
      entries
        .filter((entry) => !granted.includes(entry.code) && grantsPermission(granted, entry.code))
        .map((entry) => entry.code),
    [entries, granted],
  );
  const hasWildcard = granted.includes('*');
  const unknownCount = granted.filter((code) => code !== '*' && !catalogCodes.includes(code)).length;
  const groups = useMemo(() => groupByPlugin(entries), [entries]);
  const grantedKey = granted.join('\n');
  const catalogKey = catalogCodes.join('\n');
  const grantedSnapshot = useMemo(() => (grantedKey.length === 0 ? [] : grantedKey.split('\n')), [grantedKey]);
  const catalogSnapshot = useMemo(() => new Set(catalogKey.length === 0 ? [] : catalogKey.split('\n')), [catalogKey]);

  useEffect(() => {
    setDraft(grantedSnapshot.filter((code) => catalogSnapshot.has(code)));
  }, [grantedSnapshot, catalogSnapshot, isOpen]);

  const locked = isProtected || isSaving;
  const selectable = (codes: readonly string[]): string[] => codes.filter((code) => !covered.includes(code));
  const apply = (codes: readonly string[], checked: boolean): void => {
    setDraft((current) => {
      const next = new Set(current);
      for (const code of codes) {
        if (checked) next.add(code);
        else next.delete(code);
      }
      return Array.from(next);
    });
  };
  const invert = (codes: readonly string[]): void => {
    setDraft((current) => {
      const next = new Set(current);
      for (const code of codes) {
        if (next.has(code)) next.delete(code);
        else next.add(code);
      }
      return Array.from(next);
    });
  };

  const hasError = error !== undefined && error !== null;
  const cannotSave = locked || isLoading || hasError || entries.length === 0;
  const saveDraft = (): void => {
    if (cannotSave) return;
    onSave(hasWildcard && !draft.includes('*') ? [...draft, '*'] : draft);
  };

  return (
    <AppDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={title}
      size="settings"
      footer={
        <HStack gap={2} justify="end">
          <Button label={common('cancel')} variant="secondary" onClick={() => onOpenChange(false)} />
          <Button
            label={common('save')}
            variant="primary"
            isLoading={isSaving}
            isDisabled={cannotSave}
            onClick={saveDraft}
          />
        </HStack>
      }
    >
      <VStack gap={4} width="100%">
        {isLoading ? <LoadingSection /> : null}
        {!isLoading && hasError ? <ErrorState error={error} onRetry={onRetry} isRetrying={isRetrying} compact /> : null}
        {!isLoading && !hasError && entries.length === 0 ? (
          <Text type="supporting" color="secondary">
            {common('noItems')}
          </Text>
        ) : null}
        {!isLoading && !hasError && entries.length > 0 ? (
          <>
            {isProtected ? (
              <Text type="supporting" color="secondary">
                {t('protectedRoleNotice')}
              </Text>
            ) : null}
            {!isProtected && hasWildcard ? (
              <Text type="supporting" color="secondary">
                {t('wildcardGranted')}
              </Text>
            ) : null}
            {!isProtected && unknownCount > 0 ? (
              <Text type="supporting" color="secondary">
                {t('unknownGranted', { count: unknownCount })}
              </Text>
            ) : null}
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Text type="supporting" color="secondary">
                {t('selectedCount', { selected: draft.length + covered.length, total: entries.length })}
              </Text>
              <Button
                label={t('selectAll')}
                variant="ghost"
                size="sm"
                isDisabled={locked}
                onClick={() => apply(selectable(catalogCodes), true)}
              />
              <Button
                label={t('invertSelection')}
                variant="ghost"
                size="sm"
                isDisabled={locked}
                onClick={() => invert(selectable(catalogCodes))}
              />
              <Button
                label={t('clearSelection')}
                variant="ghost"
                size="sm"
                isDisabled={locked}
                onClick={() => apply(selectable(catalogCodes), false)}
              />
            </HStack>
            {groups.map((group) => {
              const groupCodes = group.entries.map((entry) => entry.code);
              const groupSelectable = selectable(groupCodes);
              const groupCovered = groupCodes.filter((code) => covered.includes(code));
              const value = isProtected
                ? groupCodes
                : [...draft.filter((code) => groupCodes.includes(code)), ...groupCovered];
              const selectedCount = value.length;
              return (
                <Collapsible
                  key={group.pluginId}
                  defaultIsOpen={false}
                  trigger={
                    <HStack gap={2} vAlign="center" width="100%">
                      <Text type="body" weight="bold">
                        {group.pluginId}
                      </Text>
                      <Badge
                        variant="neutral"
                        label={t('selectedCount', { selected: selectedCount, total: groupCodes.length })}
                      />
                      <StackItem size="fill">
                        <Divider />
                      </StackItem>
                    </HStack>
                  }
                >
                  <VStack gap={2} paddingBlockStart={2} width="100%">
                    <HStack gap={1} vAlign="center" justify="end">
                      <Button
                        label={t('selectAll')}
                        variant="ghost"
                        size="sm"
                        isDisabled={locked}
                        onClick={() => apply(groupSelectable, true)}
                      />
                      <Button
                        label={t('invertSelection')}
                        variant="ghost"
                        size="sm"
                        isDisabled={locked}
                        onClick={() => invert(groupSelectable)}
                      />
                    </HStack>
                    <CheckboxList
                      label={group.pluginId}
                      isLabelHidden
                      value={value}
                      density="compact"
                      hasDividers
                      isDisabled={locked}
                      onChange={(values) =>
                        setDraft((current) => mergeGroupDraft(current, groupCodes, values, covered))
                      }
                    >
                      {group.entries.map((entry) => {
                        const nameKey = permissionNameKey(entry.code);
                        const translated =
                          nameKey === null
                            ? null
                            : nameKey.namespace === 'account'
                              ? accountT.has(nameKey.key)
                                ? accountT(nameKey.key)
                                : null
                              : t.has(nameKey.key)
                                ? t(nameKey.key)
                                : null;
                        const label = translated ?? entry.displayName;
                        const description =
                          translated !== null && translated !== entry.displayName
                            ? entry.code + ' · ' + entry.displayName
                            : entry.code;
                        return (
                          <CheckboxListItem
                            key={entry.code}
                            value={entry.code}
                            label={label}
                            description={description}
                            isDisabled={locked || covered.includes(entry.code)}
                            endContent={
                              covered.includes(entry.code) ? (
                                <Token size="sm" label={t('coveredByParent')} />
                              ) : undefined
                            }
                          />
                        );
                      })}
                    </CheckboxList>
                  </VStack>
                </Collapsible>
              );
            })}
          </>
        ) : null}
        {saveError !== undefined && saveError !== null ? <ErrorState error={saveError} compact /> : null}
      </VStack>
    </AppDialog>
  );
}

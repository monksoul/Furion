import { describe, expect, it } from 'vitest';
import {
  AccessIdListSchema,
  AccessPermissionSchema,
  AccessRoleSchema,
  AccessStatusSchema,
  AccessUserSchema,
} from '@/lib/api/schemas';
import { deriveCapabilities, grantsPermission } from '@/lib/authz';
import { mergeGroupDraft } from '@/components/access/permission-draft';
import { permissionNameKey } from '@/lib/permission-names';
import { SANDBOX_PERMISSIONS } from '@/lib/authz';
import en from '../../messages/en.json';
import zhCN from '../../messages/zh-CN.json';

describe('访问管理面响应契约', () => {
  it('状态、用户、角色与权限目录按后端形状解析', () => {
    expect(AccessStatusSchema.parse({ available: true, providerPluginId: 'acme-identity' })).toEqual({
      available: true,
      providerPluginId: 'acme-identity',
    });
    expect(
      AccessUserSchema.parse({
        id: '7',
        username: 'alice',
        displayName: 'Alice',
        email: null,
        isEnabled: true,
        createdAtUtc: '2026-01-02T03:04:05Z',
        isProtected: false,
      }).username,
    ).toBe('alice');
    expect(
      AccessRoleSchema.parse({
        id: '3',
        name: 'operators',
        description: null,
        userCount: 1,
        permissionCount: 2,
        createdAtUtc: '2026-01-02T03:04:05Z',
        isProtected: true,
      }).permissionCount,
    ).toBe(2);
    expect(
      AccessPermissionSchema.parse({
        code: 'acme.sample.view',
        pluginId: 'acme',
        shortCode: 'sample.view',
        displayName: 'Sample View',
        description: null,
      }).pluginId,
    ).toBe('acme');
  });

  it('缺字段的响应解析失败', () => {
    expect(AccessUserSchema.safeParse({ id: '7', username: 'alice' }).success).toBe(false);
    expect(AccessStatusSchema.safeParse({ available: true }).success).toBe(false);
  });

  it('标识清单按字符串数组解析', () => {
    expect(AccessIdListSchema.parse(['3', '4'])).toEqual(['3', '4']);
    expect(AccessIdListSchema.safeParse([3]).success).toBe(false);
  });
});

describe('权限覆盖判断', () => {
  it('精确、通配与上级 manage 都算覆盖', () => {
    expect(grantsPermission(['acme.sample.view'], 'acme.sample.view')).toBe(true);
    expect(grantsPermission(['*'], 'acme.sample.view')).toBe(true);
    expect(grantsPermission(['acme.sample.manage'], 'acme.sample.view')).toBe(true);
    expect(grantsPermission(['acme.manage'], 'acme.sample.view')).toBe(true);
    expect(grantsPermission(['acme.sample.view'], 'acme.sample.manage')).toBe(false);
    expect(grantsPermission([], 'acme.sample.view')).toBe(false);
  });
});

const IDENTITY_PERMISSION_CODES = [
  'furion-identity.users.view',
  'furion-identity.users.manage',
  'furion-identity.roles.view',
  'furion-identity.roles.manage',
  'furion-identity.audits.view',
] as const;

function resolveMessage(messages: unknown, key: string): string | undefined {
  let current: unknown = messages;
  for (const part of key.split('.')) {
    if (current === null || typeof current !== 'object') return undefined;
    current = (current as Record<string, unknown>)[part];
  }
  return typeof current === 'string' ? current : undefined;
}

describe('权限名文案键', () => {
  it('官方插件的权限码在两套文案里都有名称', () => {
    for (const code of [...Object.values(SANDBOX_PERMISSIONS), ...IDENTITY_PERMISSION_CODES]) {
      const name = permissionNameKey(code);
      expect(name, code).not.toBeNull();
      const path = name === null ? '' : name.namespace + '.' + name.key;
      expect(resolveMessage(zhCN, path), code + ' zh-CN').toBeTruthy();
      expect(resolveMessage(en, path), code + ' en').toBeTruthy();
    }
  });

  it('沙箱权限用账户能力文案，身份权限用访问文案', () => {
    expect(permissionNameKey('furion-sandbox.plugins.view')).toEqual({
      namespace: 'account',
      key: 'cap_pluginsView',
    });
    expect(permissionNameKey('furion-identity.users.view')).toEqual({
      namespace: 'access',
      key: 'permissionNames.furion_identity_users_view',
    });
    expect(permissionNameKey('acme.sample.view')).toEqual({
      namespace: 'access',
      key: 'permissionNames.acme_sample_view',
    });
  });
});

describe('权限草稿合并', () => {
  it('只替换本分组的草稿项并保留其他分组', () => {
    expect(mergeGroupDraft(['a.1', 'b.1'], ['b.1', 'b.2'], ['b.2'], [])).toEqual(['a.1', 'b.2']);
  });

  it('被上级覆盖的权限不进草稿', () => {
    expect(mergeGroupDraft(['a.1'], ['a.1', 'a.2'], ['a.1', 'a.2'], ['a.2'])).toEqual(['a.1']);
  });

  it('取消本分组全部勾选时清空本分组', () => {
    expect(mergeGroupDraft(['a.1', 'b.1'], ['b.1'], [], [])).toEqual(['a.1']);
  });
});

describe('访问能力派生', () => {
  it('访问权限按短码与上级 manage 放行', () => {
    expect(grantsPermission(['furion-sandbox.access.view'], 'furion-sandbox.access.view')).toBe(true);
    expect(grantsPermission(['furion-sandbox.access.manage'], 'furion-sandbox.access.view')).toBe(true);
    expect(grantsPermission(['furion-sandbox.plugins.manage'], 'furion-sandbox.access.manage')).toBe(false);
  });

  it('只有查看权限时管理能力关闭', () => {
    const capabilities = deriveCapabilities(['furion-sandbox.access.view']);
    expect(capabilities.accessView).toBe(true);
    expect(capabilities.accessManage).toBe(false);
  });
});

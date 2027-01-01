import { ApiError } from '@/lib/errors';

/** 从服务端错误体读取归一化后的字段名列表 */
function serverErrorFields(error: unknown): string[] {
  if (!(error instanceof ApiError)) return [];
  const details = error.details;
  if (typeof details !== 'object' || details === null || Array.isArray(details)) return [];
  const record = details as Record<string, unknown>;
  const fields: string[] = [];
  if (typeof record.field === 'string' && record.field.length > 0) fields.push(record.field);
  for (const key of Object.keys(record)) {
    if (key !== 'field' && key.length > 0) fields.push(key);
  }
  return fields;
}

/** 按别名表把服务端字段名映射到表单字段名 */
export function serverErrorField(error: unknown, aliases: Readonly<Record<string, string>>): string | null {
  for (const field of serverErrorFields(error)) {
    const mapped = aliases[field.toLowerCase()];
    if (mapped !== undefined) return mapped;
  }
  return null;
}

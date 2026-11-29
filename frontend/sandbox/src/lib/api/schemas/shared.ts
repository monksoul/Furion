import { z } from 'zod';

/** 允许为空的文本字段，后端把缺失标量序列化为 null。 */
export const NullableText = z.string().nullable();

import { z } from 'zod';

/** 插件包扩展名 */
export const PACKAGE_EXTENSION = '.fpkg';

/**
 * 上传安装或升级时选择的插件包
 *
 * 校验是否选了文件与扩展名是否为 `.fpkg`；包体大小由服务端判定
 */
export const PackageFileSchema = z
  .custom<File>((value) => typeof File !== 'undefined' && value instanceof File, 'validation.packageRequired')
  .refine((file) => file.name.toLowerCase().endsWith(PACKAGE_EXTENSION), 'validation.packageExtension');

/** 合并一个分组的勾选结果到草稿 */
export function mergeGroupDraft(
  current: readonly string[],
  groupCodes: readonly string[],
  values: readonly string[],
  covered: readonly string[],
): string[] {
  return [...current.filter((code) => !groupCodes.includes(code)), ...values.filter((code) => !covered.includes(code))];
}

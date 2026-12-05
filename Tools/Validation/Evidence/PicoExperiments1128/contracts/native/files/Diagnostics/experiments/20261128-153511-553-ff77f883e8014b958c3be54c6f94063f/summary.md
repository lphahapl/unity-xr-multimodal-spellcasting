# 实验 20261128-153511-553-ff77f883e8014b958c3be54c6f94063f

结果只代表事件观察；unknown 不等于失败，observed 不等于技能最终效果完成。

- 试次 1: 模拟成印事件 | observed | 10.000s | 样本 1 | 匹配 1 | 首次延迟 1.000s | 
- 试次 2: 没有任何观测样本 | no-samples | 1.000s | 样本 0 | 匹配 0 | 首次延迟 -1.000s | 
- 试次 3: 有采样但预期事件没有出现 | unknown-not-observed | 1.000s | 样本 1 | 匹配 0 | 首次延迟 -1.000s | 
- 试次 4: 人工明确报告未触发 | operator-not-triggered | 1.000s | 样本 0 | 匹配 0 | 首次延迟 -1.000s | SYNTHETIC operator report, not user measurement
- 试次 5: 中途退出 | interrupted | 1.000s | 样本 0 | 匹配 0 | 首次延迟 -1.000s | simulated-pause

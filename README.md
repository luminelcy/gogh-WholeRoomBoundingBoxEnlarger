# WholeRoomBoundingBoxEnlarger

MelonLoader / IL2CPP mod for gogh. Version 1.1.0.

## 房间边界开关

在以下节点的环境按钮横排末尾加入一个边框图标按钮：

`SceneContext/CommonCanvas/UIPartsGroup/Header/P_RoomTopRightMenuObject/Adjust/EnvrionmentGroup`

- 默认开启，延续旧版本行为：局部缩放 `(10, 10, 10)`，局部位置 `(0, -3, 0)`。
- 点击关闭，恢复该房间本次加载时记录的原始缩放和位置；旋转不变。
- 25×25 的大白色立方体表示开启，17×17 的小白色立方体表示关闭。悬停提示暂时固定显示“房间边界”。
- 选择保存到 MelonPreferences 的 `[WholeRoomBoundingBoxEnlarger]` / `Enabled`，重启后保留。
- 房间延迟生成、房间替换和 UI 重建由场景事件与层级监听处理；每秒只检查一次失效的房间边界引用，不做常驻的层级遍历。
- 同时加载的房间共用开关，但各自保留原始变换。
- 图标悬停时变为 65% 亮度的灰色，移开后恢复白色。变暗在原生按钮的 `ColorBlock.fadeDuration` 内逐帧插值（取不到时回退 0.1 秒），与背景素材自身的 ColorTint 同步淡入淡出，不是瞬间跳变；动画使用 unscaled time。悬停期间切换大小保持相同颜色。线段引用仅初始化时缓存，悬停不搜索层级，颜色未变化时每帧只做一次浮点比较。
- 点击时复用相邻原生环境按钮的 `PlaySoundAsync`，播放游戏自带点击音效；不触发该原生按钮的业务点击事件。声音失败不影响边界开关，也不输出 Mod 日志。

按钮使用标准 Unity UI 组件，借用原生按钮的背景素材和提示字体，不克隆游戏的 Zenject 或点击业务组件。匹配原生按钮尺寸，并为横排增加一个按钮及间距的宽度。

1.1.0 相对 1.0.9 汇总以下改动。

**环境栏背景。** 分隔线画在 `T_AmbientMenu_Inside` 图片内部。为背景创建独立的九宫格 Sprite，固定包含分隔线的左半部分和右端圆角，只延长右侧纯色区域，避免整图拉伸造成分隔线偏离原按钮分组。共享图片资源保持不变，卸载时恢复原背景设置。

**边界图标。** 由二维方框改为线框立方体，再由连续棱改为角标风格：每条棱只绘制靠近两个顶点的 30%，中间 40% 留空，共 24 个短线段，相邻短线在顶点处组成直角，保留立方体轮廓并匹配游戏图标的四角框视觉。投影偏移 5 个 UI 单位、正面边长 10，顶部和右侧面的可见面积明显增加，整体范围仍为 15×15，适配原生 24×24 按钮。投影后位于正面内部的后方面左下角不绘制，减少对内部角和额外面的误读。两种状态都用原生图标风格的白色，只靠尺寸区分：扩大边界 25×25，原始边界 17×17。两套图标在初始化时分别按最终坐标绘制，切换状态时仅切换 GameObject 显示，线宽固定 1.5，不通过父节点缩放，因此图标变大时线条不会变粗。

**悬停提示。** 复用 `T_HoveredTips_BG` 九宫格背景、原生字体和颜色，匹配原生 `HoveredVisibleBehaviour` 的参数：指针持续悬停 1 秒后显示，62 单位垂直偏移、36 高度、68 最小宽度、左右各 24 内边距，CanvasGroup 在 0.2 秒内淡入、移开后 0.2 秒淡出，动画使用 unscaled time，不受游戏时间缩放影响。提示改用游戏原生布局链：根节点使用左右各 24 的 `HorizontalLayoutGroup` 和横向 `ContentSizeFitter`，文字容器使用 `VerticalLayoutGroup`，背景作为 `ignoreLayout` 的四边拉伸子节点，宽度随文字 Preferred Size 自动变化。提示文字固定为“房间边界”，不读 Unity Localization —— 早先按当前语言切换文案的实现（需区分 `SelectedLocale` 未就绪与英文、用 TMP `GetPreferredValues` 计算宽度以修复中文逐字竖排）已随之移除。

**悬停变暗。** 图标悬停时变为 65% 亮度的灰色，移开后恢复白色。变暗在原生按钮的 `ColorBlock.fadeDuration` 内逐帧插值（取不到时回退 0.1 秒），与背景素材自身的 ColorTint 同步淡入淡出，不是在进入和移出时瞬间切换；动画使用 unscaled time。悬停期间切换大小保持相同颜色。

**生命周期与性能。** 移除常驻的每秒场景枚举和 Transform DFS。房间场景初始化时进行最多 10 秒的短期异步就绪重试，成功后完全停止；`SceneContext`、`RoomObjectParent` 和环境菜单挂载无 `Update` 的 `RoomHierarchyWatcher`，只在子层级变化或销毁时请求重新定位。场景销毁后先调用 `RoomToggle.Destroy()` 再移出字典，显式释放独立创建的背景 Sprite 及托管委托引用。清理键列表和 DFS 栈改为复用容器，不再每秒新建。线段引用仅初始化时缓存，悬停不搜索层级，颜色未变化时每帧只做一次浮点比较。Mod 自身不输出主动日志。

## 构建与安装

需要 .NET SDK，以及游戏经 MelonLoader 生成的 `MelonLoader/Il2CppAssemblies`。
默认游戏目录为项目同级的 `gogh Focus with Your Avatar`；可通过 `-p:GameDirectory="绝对路径"` 覆盖。

```powershell
dotnet build -c Release
```

产物：`bin/Release/net6.0/WholeRoomBoundingBoxEnlarger.dll`。
退出游戏后，用此文件替换实际游戏 `Mods` 下的同名 DLL，再重新启动游戏。
不要并存新旧版本，也不要在已经被旧版扩大过边界的进程中热加载新版，否则无法取得真正的原始变换。

## 验证状态与实机检查

已通过 Release 编译；已通过 UnityExplorer 只读桥确认单人房间目标路径、原生背景/文字组件、24×24 按钮和横排布局参数。尚未加载新版进行点击和布局验证，多人场景亦待实测。

背景素材另已通过只读桥确认：512×133、原渲染类型为 Simple、分隔占位节点不含图形组件；背景分段拉伸效果仍需重启加载后实测。

建议实机检查：

1. 全新启动进入房间，确认环境栏出现边框图标，其他按钮正常且无重叠。
2. 点击关闭，通过 UnityExplorer 检查 `WholeRoomBoundingBox` 恢复原始位置和缩放；再次开启应为 `(0,-3,0)` / `(10,10,10)`。
3. 关闭后换房间、退出重进并重启游戏，确认关闭状态保留，重新开启后仍可恢复每个房间各自的原始值。
4. 检查多人房间、菜单收起/展开和不同窗口尺寸下的布局及悬停提示。

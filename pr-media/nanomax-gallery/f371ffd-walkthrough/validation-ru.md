# PR #282 — проверка НаноМакса и НаноГалереи

Проверенный исходник: [`f371ffd`](https://github.com/ArcaneSS14/arcane-new/pull/282/commits/f371ffda3d1d50cb40423ec05eeffc2ce4016d1f), дерево `f3f9fefe9af82d81bbd23914de22b949af7193ca`. Клиент, сервер и тесты скомпилированы. Ниже фактические результаты двух локальных целевых прогонов VSTest для этого исходника. Это не полный набор тестов PR.

## Интеграционные: 2 из 2

| Тест | Что подтверждает | Результат |
|---|---|---|
| [`BlockedGroupPostStaysInHistoryAndRequiresExplicitReveal`](https://github.com/ArcaneSS14/arcane-new/blob/f371ffda3d1d50cb40423ec05eeffc2ce4016d1f/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L151-L270) | Групповой пост сохранён, но скрыт у заблокировавшего. Не ищется по закрытому тексту; после закрытия поиска обычный диалог возвращается. Раскрытие по явному нажатию. | Прошёл, 60.49 с |
| [`DirectBlockRejectsBothDirectionsAndCoversOldIncomingMessages`](https://github.com/ArcaneSS14/arcane-new/blob/f371ffda3d1d50cb40423ec05eeffc2ce4016d1f/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L274-L345) | Обе стороны не могут отправить новое ЛС при блоке; старый входящий сохранён, но скрыт. После разблокировки доставка восстановлена. | Прошёл, 2.79 с |

## Модульные: 6 из 6

| Тест | Что подтверждает | Результат |
|---|---|---|
| [`GalleryUsesSquareTilesWithAConsistentGutter`](https://github.com/ArcaneSS14/arcane-new/blob/f371ffda3d1d50cb40423ec05eeffc2ce4016d1f/Content.Tests/Shared/_Arcane/Pda/PdaMessengerAndTaskTest.cs#L87-L96) | Квадратная мозаика 2/3/4 колонок и одинаковый зазор. | Прошёл |
| [`MessengerGroupTitleAndHistoryAreBounded`](https://github.com/ArcaneSS14/arcane-new/blob/f371ffda3d1d50cb40423ec05eeffc2ce4016d1f/Content.Tests/Shared/_Arcane/Pda/PdaMessengerAndTaskTest.cs#L66-L78) | Ограничения названия; при вытеснении закреплённого поста закреп очищается. | Прошёл |
| [`MessengerBackfillKeepsUniqueMessagesInOrder`](https://github.com/ArcaneSS14/arcane-new/blob/f371ffda3d1d50cb40423ec05eeffc2ce4016d1f/Content.Tests/Shared/_Arcane/Pda/PdaMessengerAndTaskTest.cs#L16-L25) | При догрузке истории сообщения не повторяются и сохраняют порядок. | Прошёл |
| [`MessengerGroupChangesAreBoundToMemberThreadAndAuthor`](https://github.com/ArcaneSS14/arcane-new/blob/f371ffda3d1d50cb40423ec05eeffc2ce4016d1f/Content.Tests/Shared/_Arcane/Pda/PdaMessengerAndTaskTest.cs#L27-L64) | Посторонний не может закрепить. Участник может закрепить; удаление закреплённого поста очищает закреп. Есть проверка прав автора и переключения реакции. Это не проверка ручного открепления в игре. | Прошёл |
| [`NanoTaskStagePreservesLegacyDoneFlag`](https://github.com/ArcaneSS14/arcane-new/blob/f371ffda3d1d50cb40423ec05eeffc2ce4016d1f/Content.Tests/Shared/_Arcane/Pda/PdaMessengerAndTaskTest.cs#L80-L86) | Соседний тест совместимости НаноДел; не новый сценарий НаноМакса. | Прошёл |
| [`MediaFitPreservesAspectAndPanStopsAtImageEdges`](https://github.com/ArcaneSS14/arcane-new/blob/f371ffda3d1d50cb40423ec05eeffc2ce4016d1f/Content.Tests/Shared/_Arcane/Pda/PdaMessengerAndTaskTest.cs#L98-L107) | Вписывание сохраняет пропорции, перемещение ограничено краями изображения. | Прошёл |

[Russian Fluent](https://github.com/ArcaneSS14/arcane-new/actions/runs/49856767372) прошёл на этой ревизии. [Build & Test Debug](https://github.com/ArcaneSS14/arcane-new/actions/runs/49856767473) был пропущен; пропуск не засчитывается как успешный запуск. Этот отчёт не подтверждает, что отправленный цитатный ответ уже снят в двух КПК, что звук проверен записью или что прошёл весь набор CI.

# PR #282 — проверка группы и профилей на `7d9d0ee`

[Исходник](https://github.com/ArcaneSS14/arcane-new/pull/282/commits/7d9d0ee1758aaed06bd5fc8f65b766a99f41cea7), дерево `87535b593edaf2964ed65f48fed4afeea01e7a98`. Повторный **целевой** прогон на этой ревизии: **6 из 6 интеграционных + 6 из 6 модульных**, без отказов и пропусков. Это не полный прогон репозитория и не повтор всех 15 интеграционных сценариев V14.

## Интеграционные проверки

| Сценарий | Что прошло |
|---|---|
| [Добавление без ранней истории](https://github.com/ArcaneSS14/arcane-new/blob/7d9d0ee1758aaed06bd5fc8f65b766a99f41cea7/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L721-L879) | Новый участник получает системную запись и новый пост, но не прежний закреп, старую цитату или прежнее вложение. После смены ID/переподключения граница истории сохраняется. |
| [Четыре автора](https://github.com/ArcaneSS14/arcane-new/blob/7d9d0ee1758aaed06bd5fc8f65b766a99f41cea7/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L349-L415) | Группа четырёх, четыре действительные отправки. Внутри каждого из трёх входящих пузырей видна метка нужного имени с ненулевой шириной. |
| [Черновик настроек группы](https://github.com/ArcaneSS14/arcane-new/blob/7d9d0ee1758aaed06bd5fc8f65b766a99f41cea7/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L626-L720) | Переход в каталог значков и обратно не стирает правки заголовка; изменения применяются после сохранения. |
| [Профиль участника, возврат и звук](https://github.com/ArcaneSS14/arcane-new/blob/7d9d0ee1758aaed06bd5fc8f65b766a99f41cea7/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L879) | Возврат открывает состав той же группы; действие «Звук» относится к выбранному человеку. |
| [Значок меняет создатель](https://github.com/ArcaneSS14/arcane-new/blob/7d9d0ee1758aaed06bd5fc8f65b766a99f41cea7/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L570-L625) | Установка или снятие штатного значка разрешены владельцу группы. |
| [Двусторонний блок ЛС](https://github.com/ArcaneSS14/arcane-new/blob/7d9d0ee1758aaed06bd5fc8f65b766a99f41cea7/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L274-L346) | Новые ЛС запрещены в обе стороны, прежний входящий скрывается, после снятия блока доставка возобновляется. |

## Модульные проверки и CI

[Все шесть модульных тестов](https://github.com/ArcaneSS14/arcane-new/blob/7d9d0ee1758aaed06bd5fc8f65b766a99f41cea7/Content.Tests/Shared/_Arcane/Pda/PdaMessengerAndTaskTest.cs#L16-L107) прошли: порядок и отсутствие дублей в истории; права автора/участника, действия с сообщениями; ограничения названия и истории; мозаика; размеры и перемещение при зуме; соседняя проверка совместимости НаноДел.

[Russian Fluent](https://github.com/ArcaneSS14/arcane-new/actions/runs/49865366600) прошёл. [Build & Test Debug](https://github.com/ArcaneSS14/arcane-new/actions/runs/49865366517) и пять других workflow на этом head пропущены. Разные физические КПК с выданными ID показаны на нативных кадрах отдельно; один локальный оператор последовательно переключал их. Это не запись четырёх одновременных игроков.

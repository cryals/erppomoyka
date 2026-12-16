# PR #282 — проверка НаноМакса и НаноГалереи на `a5d7bfc`

[Исходник](https://github.com/ArcaneSS14/arcane-new/pull/282/commits/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584), дерево `cd2adc7ddf0670aa78e21dffaa714ebaa46665a4`. На нём локально прошёл весь **целевой** набор НаноМакса и НаноГалереи: **15 интеграционных и 6 модульных**, без отказов и пропусков. Это не полный набор тестов репозитория.

## Четыре участника в одном чате

[`FourPersonChatShowsTheAuthorOfEachIncomingMessage`](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L349-L415) прошёл за **1,67 с**. Создана группа из четырёх разных ID. С каждого из четырёх КПК через штатный интерфейс отправлено различимое сообщение. Сервер подтвердил четыре записи в одной беседе. В клиенте четвёртого отправителя тест нашёл его собственный текст и три чужих коротких сообщения. Внутри каждого входящего пузыря он нашёл метку с нужным именем, которая находится в визуальном дереве и имеет ненулевую ширину.

Это проверка действий и расчёта разметки на клиенте, не запись четырёх одновременных игроков. Сторону собственного пузыря, соответствие видимого портрета и читаемость полного имени при обычном масштабе окна показывают отдельно реальные кадры.

## Остальные интеграционные проверки

| Сценарий | Фактический результат |
|---|---|
| [Личная строка «Ответить»](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L67) | Прошёл: единственная приватная строка для выданной ID, ссылка открыла только нужный тред. Это не отправка ответа с цитатой. |
| [Блок в общей группе](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L151-L271) | Прошёл: пост остаётся в истории и раскрывается по нажатию; поиск не находит скрытый текст, а при закрытии возвращает список. |
| [Двусторонний блок ЛС](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L274-L346) | Прошёл: новые ЛС запрещены в обе стороны, старые входящие скрываются, после снятия блока доставка возобновляется. |
| [Перенос ID между КПК](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L418) | Прошёл: личная и групповая история и настройки следуют за выданной ID. |
| [Штатные КПК и картриджи](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L550) | Прошли четыре варианта: Passenger, Navy Captain, High Command и Syndicate Operative. Совместимый второй картридж не дублирует НаноМакс. |
| [Портрет должности](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L52) | Прошёл: штатная униформа вместо выбранной или фактически экипированной одежды. |
| [Участник → профиль → назад](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L617) | Прошёл: обратный переход вернул состав; переключатель звука нацелен на выбранного человека. |
| [Право на значок группы](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/PdaMessengerTest.cs#L571) | Прошёл: установить или снять значок из каталога может создатель. |
| [Снять настоящий холст](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/NanoGalleryTest.cs#L16) | Прошёл: холст сохраняется в фоне, повтор раньше 5 секунд не добавляет запись. |
| [Ёмкость, название и удаление](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/NanoGalleryTest.cs#L61) | Прошёл: ограничение ёмкости и реальные команды сохранения названия/удаления. |
| [Копия и ограничение размера](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.IntegrationTests/Tests/_Arcane/NanoGalleryTest.cs#L123) | Прошёл: сохраняется отдельная копия, слишком большое изображение ограничивается с сохранением пропорций. |

## Модульные проверки: 6 из 6

[Все шесть тестов](https://github.com/ArcaneSS14/arcane-new/blob/a5d7bfc0fd0ad62bc90dab29e4c42d622893d584/Content.Tests/Shared/_Arcane/Pda/PdaMessengerAndTaskTest.cs#L16-L107) прошли: порядок и отсутствие дублей при догрузке; права автора и участника, закреп и очистка закрепа после удаления; предел названия и истории; квадратная мозаика 2/3/4 колонок; пропорции при вписывании и границы панорамирования; соседний регрессионный тест НаноДел.

За пределами прогона: визуальная цепочка отправленного цитатного ответа на обоих КПК, ручное «Открепить» через контекстное меню, аудиозапись DND и весь набор тестов репозитория. [Build & Test Debug](https://github.com/ArcaneSS14/arcane-new/actions/runs/49860336226) на этом head пропущен. [Russian Fluent](https://github.com/ArcaneSS14/arcane-new/actions/runs/49860336334) прошёл.

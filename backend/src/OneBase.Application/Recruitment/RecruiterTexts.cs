using System.Globalization;

namespace OneBase.Application.Recruitment;

/// <summary>
/// Сообщения кандидату без модели — на его языке и графике: русский, узбекский латиницей, узбекский кириллицей. Латиница не превращается в
/// кириллицу и обратно: у каждого варианта свой текст.
/// </summary>
public static class RecruiterTexts
{
    private static string P(CandidateLang l, string ru, string uzLatn, string uzCyrl) => CandidateLanguages.Pick(l, ru, uzLatn, uzCyrl);

    /// <summary>Время собеседования для кандидата: «12.11 10:00».</summary>
    public static string At(DateTimeOffset localTime) => localTime.ToString("dd.MM HH:mm", CultureInfo.InvariantCulture);

    public static string TimeZoneNote(CandidateLang l) => P(l, "время Ташкента", "Toshkent vaqti", "Тошкент вақти");

    /// <summary>Варианты времени: «1) пн 10.11, 10:00» — день недели на языке кандидата.</summary>
    public static string Slots(CandidateLang l, IEnumerable<DateTimeOffset> localStarts) =>
        string.Join('\n', localStarts.Select((s, i) => $"{i + 1}) {CandidateLanguages.Day(l, s.DayOfWeek)} {s:dd.MM}, {s:HH:mm}"));

    public static string ChooseNumber(CandidateLang l) => P(l, "Напишите номер варианта.", "Variant raqamini yozing.", "Вариант рақамини ёзинг.");

    public static string Invitation(CandidateLang l) => P(l,
        "Ваш опыт заинтересовал нас. Хотели бы пригласить Вас на собеседование. Какое из предложенных времён Вам удобно?",
        "Sizning nomzodingiz bizni qiziqtirdi. Sizni suhbatga taklif qilmoqchimiz. Quyidagi vaqtlardan qaysi biri sizga qulay?",
        "Сизнинг номзодингиз бизни қизиқтирди. Сизни суҳбатга таклиф қилмоқчимиз. Қуйидаги вақтлардан қайси бири сизга қулай?");

    /// <summary>Подсказка к вариантам: можно попросить другое время или отказаться.</summary>
    public static string SlotOptions(CandidateLang l) => P(l,
        "Если ни один не подходит — напишите «другое время».",
        "Hech biri to'g'ri kelmasa — «boshqa vaqt» deb yozing.",
        "Ҳеч бири тўғри келмаса — «бошқа вақт» деб ёзинг.");

    public static string SlotTaken(CandidateLang l) => P(l, "Это время только что заняли. Другие варианты:", "Bu vaqt band bo'lib qoldi. Boshqa variantlar:",
        "Бу вақт банд бўлиб қолди. Бошқа вариантлар:");

    public static string OtherSlots(CandidateLang l) => P(l, "Хорошо, вот другие варианты:", "Mayli, boshqa variantlar:", "Майли, бошқа вариантлар:");

    /// <summary>Названное кандидатом время занято — ближайшие свободные.</summary>
    public static string WishBusy(CandidateLang l) => P(l, "На это время, к сожалению, уже занято. Ближайшее свободное:",
        "Afsuski, bu vaqt band. Eng yaqin bo'sh vaqtlar:", "Афсуски, бу вақт банд. Энг яқин бўш вақтлар:");

    /// <summary>Свободное время по пожеланию кандидата (день, промежуток).</summary>
    public static string WishSlots(CandidateLang l) => P(l, "Есть такое свободное время:", "Bo'sh vaqtlarni ko'rdim — quyidagi variantlar bor:",
        "Бўш вақтларни кўрдим — қуйидаги вариантлар бор:");

    public static string NoSlots(CandidateLang l) => P(l,
        "Время собеседования с Вами согласует сотрудник HR — он напишет здесь.",
        "Suhbat vaqtini HR xodimi siz bilan kelishadi — u shu yerga yozadi.",
        "Суҳбат вақтини HR ходими сиз билан келишади — у шу ерга ёзади.");

    public static string SlotTakenNoOther(CandidateLang l) => P(l,
        "Это время только что заняли. Сотрудник HR предложит Вам другое время.",
        "Bu vaqt band bo'lib qoldi. HR xodimi sizga boshqa vaqtni taklif qiladi.",
        "Бу вақт банд бўлиб қолди. HR ходими сизга бошқа вақтни таклиф қилади.");

    /// <summary>Формат и место: «в офисе, адрес: …», «онлайн: ссылка», «по телефону».</summary>
    public static string? Where(CandidateLang l, string format, string? location, string? meetingUrl) => format switch
    {
        "online" => P(l, "Онлайн", "Onlayn", "Онлайн") + (meetingUrl is { Length: > 0 } u ? P(l, $", ссылка: {u}", $", havola: {u}", $", ҳавола: {u}") : string.Empty),
        "phone" => P(l, "По телефону", "Telefon orqali", "Телефон орқали"),
        _ => location is { Length: > 0 } a ? P(l, $"В офисе, адрес: {a}", $"Ofisda, manzil: {a}", $"Офисда, манзил: {a}") : null,
    };

    public static string Booked(CandidateLang l, string at, string? where, string? interviewer = null) =>
        P(l, $"Отлично, собеседование назначено на {at} ({TimeZoneNote(l)}).", $"Ajoyib, suhbat {at} ga belgilandi ({TimeZoneNote(l)}).",
            $"Ажойиб, суҳбат {at} га белгиланди ({TimeZoneNote(l)}).")
        + (where is null ? string.Empty : $" {where}.")
        + (string.IsNullOrWhiteSpace(interviewer) ? string.Empty
            : P(l, $" Собеседование проведёт {interviewer}.", $" Suhbatni {interviewer} o'tkazadi.", $" Суҳбатни {interviewer} ўтказади."))
        + P(l, " Напомню за сутки. Если планы изменятся — напишите сюда.", " Bir kun oldin eslataman. Rejalar o'zgarsa — shu yerga yozing.",
            " Бир кун олдин эслатаман. Режалар ўзгарса — шу ерга ёзинг.");

    /// <summary>HR предложил одно время — кандидат подтверждает «да» или просит другое.</summary>
    public static string ConfirmTime(CandidateLang l, string at, string? where) =>
        P(l, $"Предлагаем собеседование {at} ({TimeZoneNote(l)}).", $"Sizga suhbatni {at} da ({TimeZoneNote(l)}) taklif qilamiz.",
            $"Сизга суҳбатни {at} да ({TimeZoneNote(l)}) таклиф қиламиз.")
        + (where is null ? string.Empty : $" {where}.")
        + P(l, " Вам удобно? Ответьте «да» или напишите, какое время подходит.", " Sizga qulaymi? «Ha» deb javob bering yoki qaysi vaqt qulayligini yozing.",
            " Сизга қулайми? «Ҳа» деб жавоб беринг ёки қайси вақт қулайлигини ёзинг.");

    public static string Rescheduled(CandidateLang l, string at, string? where) =>
        P(l, $"Собеседование перенесено на {at} ({TimeZoneNote(l)}).", $"Suhbat {at} ga ko'chirildi ({TimeZoneNote(l)}).",
            $"Суҳбат {at} га кўчирилди ({TimeZoneNote(l)}).")
        + (where is null ? string.Empty : $" {where}.")
        + P(l, " Вам удобно? Ответьте «да» или напишите, какое время подходит.", " Sizga qulaymi? «Ha» deb javob bering yoki qaysi vaqt qulayligini yozing.",
            " Сизга қулайми? «Ҳа» деб жавоб беринг ёки қайси вақт қулайлигини ёзинг.");

    public static string ConfirmedThanks(CandidateLang l, string at) => P(l,
        $"Спасибо, ждём Вас {at} ({TimeZoneNote(l)}).", $"Rahmat, sizni {at} da kutamiz ({TimeZoneNote(l)}).", $"Раҳмат, сизни {at} да кутамиз ({TimeZoneNote(l)}).");

    public static string Cancelled(CandidateLang l, string at) => P(l,
        $"Собеседование {at} отменено. Если захотите выбрать другое время — напишите сюда.",
        $"{at} dagi suhbat bekor qilindi. Boshqa vaqtni tanlamoqchi bo'lsangiz, shu yerga yozing.",
        $"{at} даги суҳбат бекор қилинди. Бошқа вақтни танламоқчи бўлсангиз, шу ерга ёзинг.");

    public static string Declined(CandidateLang l) => P(l,
        "Хорошо, приглашение отменено. Если передумаете — напишите сюда.",
        "Tushunarli, taklif bekor qilindi. Fikringiz o'zgarsa, shu yerga yozing.",
        "Тушунарли, таклиф бекор қилинди. Фикрингиз ўзгарса, шу ерга ёзинг.");

    /// <summary>
    /// Одно короткое подтверждение отказа (намерения кандидата) — без уговоров и без новых предложений. Нашёл работу — с поздравлением.
    /// </summary>
    public static string RefusalAck(CandidateLang l, CandidateIntent intent) => intent switch
    {
        CandidateIntent.FoundAnotherJob => P(l,
            "Поздравляем с новой работой! Спасибо, что сообщили.",
            "Yangi ishingiz bilan tabriklaymiz! Xabar berganingiz uchun rahmat.",
            "Янги ишингиз билан табриклаймиз! Хабар берганингиз учун раҳмат."),
        CandidateIntent.InterviewDeclined => Declined(l),
        _ => P(l,
            "Поняли Вас, спасибо, что сообщили. По этой вакансии больше беспокоить не будем.",
            "Tushundik, xabar berganingiz uchun rahmat. Bu vakansiya bo'yicha boshqa bezovta qilmaymiz.",
            "Тушундик, хабар берганингиз учун раҳмат. Бу вакансия бўйича бошқа безовта қилмаймиз."),
    };

    /// <summary>Пауза по просьбе кандидата: когда напишем снова (дата — «15.12.2026»).</summary>
    public static string PauseAck(CandidateLang l, DateOnly day)
    {
        var date = day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        return P(l, $"Хорошо, напишем Вам {date}. Если будете готовы раньше — напишите сюда.",
            $"Xo'p, sizga {date} kuni yozamiz. Oldinroq tayyor bo'lsangiz — shu yerga yozing.",
            $"Хўп, сизга {date} куни ёзамиз. Олдинроқ тайёр бўлсангиз — шу ерга ёзинг.");
    }

    /// <summary>Одно разрешённое повторное обращение после паузы, которую попросил кандидат.</summary>
    public static string Recontact(CandidateLang l, string? name, string vacancy) => P(l,
        $"Здравствуйте{(name is null ? string.Empty : $", {name}")}! Вы просили написать позже. Вакансия «{vacancy}» ещё открыта — она Вам актуальна?",
        $"Assalomu alaykum{(name is null ? string.Empty : $", {name}")}! Keyinroq yozishimizni so'ragan edingiz. «{vacancy}» vakansiyasi hali ochiq — siz uchun dolzarbmi?",
        $"Ассалому алайкум{(name is null ? string.Empty : $", {name}")}! Кейинроқ ёзишимизни сўраган эдингиз. «{vacancy}» вакансияси ҳали очиқ — сиз учун долзарбми?");

    public static string Reminder(CandidateLang l, string at, string? where) =>
        P(l, $"Напоминаем: собеседование {at} ({TimeZoneNote(l)}).", $"Eslatma: suhbat {at} da ({TimeZoneNote(l)}).", $"Эслатма: суҳбат {at} да ({TimeZoneNote(l)}).")
        + (where is null ? string.Empty : $" {where}.")
        + P(l, " Если нужно перенести — напишите сюда.", " Vaqtni o'zgartirish kerak bo'lsa, shu yerga yozing.", " Вақтни ўзгартириш керак бўлса, шу ерга ёзинг.");

    public static string FollowUp(CandidateLang l, string? name, string vacancy) => P(l,
        $"Здравствуйте{(name is null ? string.Empty : $", {name}")}! Удалось подумать о вакансии «{vacancy}»? Если остались вопросы — пишите, я на связи.",
        $"Assalomu alaykum{(name is null ? string.Empty : $", {name}")}! «{vacancy}» vakansiyasi bo'yicha o'ylab ko'rdingizmi? Savollaringiz bo'lsa, yozing — men shu yerdaman.",
        $"Ассалому алайкум{(name is null ? string.Empty : $", {name}")}! «{vacancy}» вакансияси бўйича ўйлаб кўрдингизми? Саволларингиз бўлса, ёзинг — мен шу ердаман.");

    /// <summary>Не приглашаем сами (оценка ниже порога вакансии) — без обещаний и без отказа: решают сотрудники.</summary>
    public static string PassToColleagues(CandidateLang l) => P(l,
        "Спасибо за ответы! Передаю Вашу анкету коллегам — они свяжутся с Вами здесь.",
        "Javoblaringiz uchun rahmat! Anketangizni hamkasblarimga topshiraman — ular shu yerda siz bilan bog'lanishadi.",
        "Жавобларингиз учун раҳмат! Анкетангизни ҳамкасбларимга топшираман — улар шу ерда сиз билан боғланишади.");

    /// <summary>Стажёру: поздравление и ссылка на обучающие материалы (свой текст HR — с подстановкой {имя}, {вакансия}, {ссылка}).</summary>
    public static string Training(CandidateLang l, string? name, string vacancy, string url, string? custom)
    {
        if (!string.IsNullOrWhiteSpace(custom))
        {
            var text = custom.Trim().Replace("{имя}", name ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("{вакансия}", vacancy, StringComparison.OrdinalIgnoreCase).Replace("{ссылка}", url, StringComparison.OrdinalIgnoreCase);
            return text.Contains(url, StringComparison.Ordinal) ? text : $"{text}\n{url}"; // ссылку не забыть, даже если её нет в шаблоне
        }

        return P(l,
            $"Здравствуйте{(name is null ? string.Empty : $", {name}")}! Поздравляем с началом стажировки по вакансии «{vacancy}». Обучающие материалы: {url}\n" +
            "Пожалуйста, изучите их — это поможет быстрее войти в работу.",
            $"Assalomu alaykum{(name is null ? string.Empty : $", {name}")}! «{vacancy}» vakansiyasi bo'yicha amaliyot boshlangani bilan tabriklaymiz. O'quv materiallari: {url}\n" +
            "Iltimos, ular bilan tanishib chiqing — bu ishga tezroq kirishishga yordam beradi.",
            $"Ассалому алайкум{(name is null ? string.Empty : $", {name}")}! «{vacancy}» вакансияси бўйича амалиёт бошлангани билан табриклаймиз. Ўқув материаллари: {url}\n" +
            "Илтимос, улар билан танишиб чиқинг — бу ишга тезроқ киришишга ёрдам беради.");
    }

    /// <summary>Название карточки места офиса в Telegram (под ним — адрес).</summary>
    public static string OfficeTitle(CandidateLang l) => P(l, "Офис", "Ofis", "Офис");

    /// <summary>Строка со ссылкой на офис в картах — отдельной строкой, чтобы ссылка открывалась целиком (без точки после неё).</summary>
    public static string OfficeLink(CandidateLang l, string url) => P(l, $"📍 Локация офиса: {url}", $"📍 Ofis lokatsiyasi: {url}", $"📍 Офис локацияси: {url}");

    /// <summary>Сообщение и под ним ссылка на офис в картах; ссылки нет или она уже есть в тексте — сообщение как есть.</summary>
    public static string WithMap(CandidateLang l, string text, string? url) =>
        string.IsNullOrWhiteSpace(url) || text.Contains(url, StringComparison.OrdinalIgnoreCase) ? text : $"{text.TrimEnd()}\n\n{OfficeLink(l, url)}";

    /// <summary>Шаблон HR «Адрес офиса»: адрес, если есть, что взять с собой, и ссылка на карту.</summary>
    public static string OfficeAddress(CandidateLang l, string address, string? instructions, string? mapUrl = null) => WithMap(l,
        P(l, $"Наш офис: {address}.", $"Ofisimiz manzili: {address}.", $"Офисимиз манзили: {address}.")
        + (string.IsNullOrWhiteSpace(instructions) ? string.Empty : $" {instructions.Trim().TrimEnd('.')}."), mapUrl);

    /// <summary>Шаблон HR «Пригласить на собеседование» — без времени: время HR назначает сам или кандидат выбирает из вариантов.</summary>
    public static string InviteByHr(CandidateLang l, string? vacancy) => P(l,
        $"Приглашаем Вас на собеседование{(vacancy is null ? string.Empty : $" на вакансию «{vacancy}»")}. Подскажите, когда Вам удобно?",
        $"Sizni{(vacancy is null ? string.Empty : $" «{vacancy}» vakansiyasi bo'yicha")} suhbatga taklif qilamiz. Qachon sizga qulay?",
        $"Сизни{(vacancy is null ? string.Empty : $" «{vacancy}» вакансияси бўйича")} суҳбатга таклиф қиламиз. Қачон сизга қулай?");

    /// <summary>
    /// Отказ кандидату (шаблон HR «Отказ — вежливо»; по нему же отвечает AI-рекрутер, если кандидату уже отказали): обращение «Сардор Ака,» —
    /// <see cref="CandidateNames.Address"/>; имени нет — приветствие. Без причин отказа, с обещанием обратиться, если понадобится его опыт.
    /// </summary>
    public static string PoliteRejection(CandidateLang l, string? address) =>
        (address is null ? P(l, "Здравствуйте!", "Assalomu alaykum!", "Ассалому алайкум!") : $"{address},") + "\n" + P(l,
            "Большое спасибо за интерес к нашей компании! К сожалению, сейчас мы не готовы пригласить Вас на следующий этап. Ценим Ваше внимание и будем " +
            "рады взаимодействию в будущем. Наше общение сохранится в нашей базе, и в случае потребности в Вашем опыте мы обязательно обратимся.",
            "Kompaniyamizga qiziqish bildirganingiz uchun katta rahmat! Afsuski, hozircha Sizni keyingi bosqichga taklif qila olmaymiz. E'tiboringizni " +
            "qadrlaymiz va kelajakda hamkorlik qilishdan xursand bo'lamiz. Suhbatimiz bazamizda saqlanadi va tajribangizga ehtiyoj tug'ilsa, albatta Siz bilan bog'lanamiz.",
            "Компаниямизга қизиқиш билдирганингиз учун катта раҳмат! Афсуски, ҳозирча Сизни кейинги босқичга таклиф қила олмаймиз. Эътиборингизни " +
            "қадрлаймиз ва келажакда ҳамкорлик қилишдан хурсанд бўламиз. Суҳбатимиз базамизда сақланади ва тажрибангизга эҳтиёж туғилса, албатта Сиз билан боғланамиз.");

    public static string Handoff(CandidateLang l) => P(l,
        "Передаю Ваш вопрос сотруднику HR — он скоро ответит Вам здесь.",
        "Savolingizni HR xodimiga topshiraman — u tez orada shu yerda javob beradi.",
        "Саволингизни HR ходимига топшираман — у тез орада шу ерда жавоб беради.");

    /// <summary>Резюме получено и обрабатывается — без обещаний, что его уже изучили.</summary>
    public static string ResumeReceived(CandidateLang l) => P(l,
        "Спасибо, я получил Ваше резюме. Сейчас оно обрабатывается, и мы свяжемся с Вами.",
        "Rezyumeyingizni oldim. Hujjatni ko'rib chiqyapman. Sizga tez orada javob beraman.",
        "Резюмейингизни олдим. Ҳужжатни кўриб чиқяпман. Сизга тез орада жавоб бераман.");

    public static string ResumeLost(CandidateLang l) => P(l,
        "Не получилось получить файл — пришлите его, пожалуйста, ещё раз.",
        "Faylni qabul qila olmadim — iltimos, uni qayta yuboring.",
        "Файлни қабул қила олмадим — илтимос, уни қайта юборинг.");

    public static string ResumeUnreadable(CandidateLang l) => P(l,
        "Не получилось открыть файл — похоже, он повреждён. Пришлите, пожалуйста, резюме ещё раз в PDF, Word или фото.",
        "Faylni ocha olmadim — shikastlangan ko'rinadi. Iltimos, rezyumeni PDF, Word yoki rasm ko'rinishida qayta yuboring.",
        "Файлни оча олмадим — шикастланган кўринади. Илтимос, резюмени PDF, Word ёки расм кўринишида қайта юборинг.");

    public static string FileUnsupported(CandidateLang l) => P(l,
        "Этот формат файла я не открою. Пришлите резюме в PDF, Word (DOC, DOCX) или фото (JPG, PNG).",
        "Bu fayl formatini ocha olmayman. Rezyumeni PDF, Word (DOC, DOCX) yoki rasm (JPG, PNG) ko'rinishida yuboring.",
        "Бу файл форматини оча олмайман. Резюмени PDF, Word (DOC, DOCX) ёки расм (JPG, PNG) кўринишида юборинг.");

    // ---------- Новый день и возвращение ----------

    /// <summary>Приветствие нового дня (new_day) или после перерыва в несколько дней (returning) — один раз за день.</summary>
    public static string Greeting(CandidateLang l, string kind, string? name)
    {
        var to = name is null ? string.Empty : $", {name}";
        return kind == "returning"
            ? P(l, $"Здравствуйте{to}! Рад снова Вас видеть.", $"Assalomu alaykum{to}! Sizni yana ko'rganimdan xursandman.",
                $"Ассалому алайкум{to}! Сизни яна кўрганимдан хурсандман.")
            : P(l, $"Здравствуйте{to}!", $"Assalomu alaykum{to}!", $"Ассалому алайкум{to}!");
    }

    // ---------- Собеседование: время называет кандидат ----------

    /// <summary>Приглашение без списка вариантов: кандидат сам называет удобный день и время, система сверяет с календарём.</summary>
    public static string InviteAskTime(CandidateLang l) => P(l,
        "Отлично! Приглашаем Вас на собеседование. Когда Вам было бы удобно прийти?",
        "Ajoyib! Sizni suhbatga taklif qilamiz. Qachon kelish sizga qulay bo'ladi?",
        "Ажойиб! Сизни суҳбатга таклиф қиламиз. Қачон келиш сизга қулай бўлади?");

    public static string AskTime(CandidateLang l) => P(l,
        "Подскажите, пожалуйста, в какой день и в какое время Вам удобно прийти на собеседование?",
        "Ayting-chi, suhbatga qaysi kuni va soat nechada kelish qulay?",
        "Айтинг-чи, суҳбатга қайси куни ва соат нечада келиш қулай?");

    /// <summary>Два варианта времени: «вт 17.11 в 14:30 или в 15:00», в разные дни — «вт 17.11 в 17:30 или ср 18.11 в 09:00».</summary>
    public static string Moments(CandidateLang l, DateTimeOffset a, DateTimeOffset b) => a.Date == b.Date
        ? P(l, $"{Moment(l, a)} или в {b:HH:mm}", $"{Moment(l, a)} yoki {b:HH:mm}", $"{Moment(l, a)} ёки {b:HH:mm}")
        : P(l, $"{Moment(l, a)} или {Moment(l, b)}", $"{Moment(l, a)} yoki {Moment(l, b)}", $"{Moment(l, a)} ёки {Moment(l, b)}");

    /// <summary>Время собеседования для кандидата: «пт 12.12 в 14:30».</summary>
    public static string Moment(CandidateLang l, DateTimeOffset local) =>
        P(l, $"{CandidateLanguages.Day(l, local.DayOfWeek)} {local:dd.MM} в {local:HH:mm}", $"{CandidateLanguages.Day(l, local.DayOfWeek)} {local:dd.MM} soat {local:HH:mm}",
            $"{CandidateLanguages.Day(l, local.DayOfWeek)} {local:dd.MM} соат {local:HH:mm}");

    /// <summary>
    /// Названное время не подходит — почему (busy — занято другим собеседованием, hours — вне часов собеседований, day_off — нерабочий день,
    /// soon — слишком скоро или уже прошло) и ближайшее свободное время с вопросом «удобно?».
    /// </summary>
    public static string SlotAlternative(CandidateLang l, string reason, string? asked, string alternative, TimeOnly dayStart, TimeOnly dayEnd, bool two = false)
    {
        var head = reason switch
        {
            "busy_interview" => P(l, $"К сожалению, на {asked ?? "это время"} уже запланировано собеседование.", $"Afsuski, {asked ?? "bu vaqt"}ga boshqa suhbat belgilangan.",
                $"Афсуски, {asked ?? "бу вақт"}га бошқа суҳбат белгиланган."),
            "busy" => P(l, $"К сожалению, {asked ?? "это время"} уже занято.", $"Afsuski, {asked ?? "bu vaqt"} band.", $"Афсуски, {asked ?? "бу вақт"} банд."),
            "window" => string.Empty,
            "hours" => P(l, $"Собеседования проходят с {dayStart:HH:mm} до {dayEnd:HH:mm}.", $"Suhbatlar soat {dayStart:HH:mm} dan {dayEnd:HH:mm} gacha o'tadi.",
                $"Суҳбатлар соат {dayStart:HH:mm} дан {dayEnd:HH:mm} гача ўтади."),
            "day_off" => P(l, "В этот день собеседований нет.", "Bu kuni suhbatlar o'tkazilmaydi.", "Бу куни суҳбатлар ўтказилмайди."),
            _ => P(l, "На это время записаться уже не получится.", "Bu vaqtga yozilib bo'lmaydi.", "Бу вақтга ёзилиб бўлмайди."),
        };
        var offer = two
            ? P(l, $"Могу предложить Вам {alternative}. Какое время Вам удобнее?", $"Sizga {alternative} ni taklif qila olaman. Qaysi vaqt qulayroq?",
                $"Сизга {alternative} ни таклиф қила оламан. Қайси вақт қулайроқ?")
            : P(l, $"Могу предложить Вам {alternative}. Вам будет удобно?", $"Sizga {alternative} ni taklif qila olaman. Qulaymi?",
                $"Сизга {alternative} ни таклиф қила оламан. Қулайми?");
        return head.Length == 0 ? offer : head + " " + offer;
    }

    // ---------- Голосовые сообщения ----------

    public static string VoiceFailed(CandidateLang l) => P(l,
        "Не получилось прослушать голосовое сообщение. Напишите, пожалуйста, ответ текстом.",
        "Ovozli xabarni tinglab bo'lmadi. Iltimos, javobni matn bilan yozing.",
        "Овозли хабарни тинглаб бўлмади. Илтимос, жавобни матн билан ёзинг.");

    public static string VoiceEmpty(CandidateLang l) => P(l,
        "В голосовом сообщении ничего не слышно — напишите, пожалуйста, текстом или запишите ещё раз.",
        "Ovozli xabarda hech narsa eshitilmadi — iltimos, matn bilan yozing yoki qayta yozib yuboring.",
        "Овозли хабарда ҳеч нарса эшитилмади — илтимос, матн билан ёзинг ёки қайта ёзиб юборинг.");

    // ---------- Квалификация: вопрос без модели ----------

    /// <summary>
    /// Следующий вопрос квалификации без модели (когда AI пытался пригласить раньше времени, а переписать ответ не смог): по ключу пункта.
    /// Профильные вопросы агента и супервайзера — по подписи пункта.
    /// </summary>
    public static string QualificationAsk(CandidateLang l, string key, string? city, string label, bool districts = false) => key switch
    {
        "interest" => P(l, "Подскажите, эта вакансия Вам интересна?", "Ayting-chi, bu vakansiya sizga qiziqmi?", "Айтинг-чи, бу вакансия сизга қизиқми?"),
        "full_name" => P(l, "Подскажите, пожалуйста, как Вас зовут?", "Ismingiz nima?", "Исмингиз нима?"),
        "city" => P(l, "В каком городе или районе Вы живёте?", "Qaysi shahar yoki tumanda yashaysiz?", "Қайси шаҳар ёки туманда яшайсиз?"),
        "age" => P(l, "Сколько Вам лет?", "Yoshingiz nechada?", "Ёшингиз нечада?"),
        "specialty_experience" => P(l, "Есть ли у Вас опыт работы по этой специальности? Сколько лет?", "Bu mutaxassislik bo'yicha ish tajribangiz bormi? Necha yil?",
            "Бу мутахассислик бўйича иш тажрибангиз борми? Неча йил?"),
        "work_history" => P(l, "Где Вы работали раньше и сколько времени?", "Avval qayerda va qancha vaqt ishlagansiz?", "Аввал қаерда ва қанча вақт ишлагансиз?"),
        "duties" => P(l, "Какие обязанности Вы выполняли на прошлой работе?", "Oldingi ishingizda qanday vazifalarni bajargansiz?",
            "Олдинги ишингизда қандай вазифаларни бажаргансиз?"),
        "reason_for_leaving" => P(l, "Почему Вы ушли с прошлого места работы?", "Oldingi ish joyingizdan nima uchun ketgansiz?",
            "Олдинги иш жойингиздан нима учун кетгансиз?"),
        "region_ok" when districts && city is not null => P(l, $"Работа — в районах: {city}. Вам там удобно работать?",
            $"Ish — quyidagi tumanlarda: {city}. Sizga u yerda ishlash qulaymi?", $"Иш — қуйидаги туманларда: {city}. Сизга у ерда ишлаш қулайми?"),
        "region_ok" => city is null
            ? P(l, "Работа — в регионе вакансии. Вам там удобно работать?", "Ish — vakansiya hududida. Sizga u yerda ishlash qulaymi?",
                "Иш — вакансия ҳудудида. Сизга у ерда ишлаш қулайми?")
            : P(l, $"Регион работы — {city}. Вам там удобно работать?", $"Ish hududi — {city}. Sizga u yerda ishlash qulaymi?",
                $"Иш ҳудуди — {city}. Сизга у ерда ишлаш қулайми?"),
        "commute" => P(l, "Есть ли у Вас возможность добираться до места работы?", "Ish joyiga borib kelish imkoniyatingiz bormi?",
            "Иш жойига бориб келиш имкониятингиз борми?"),
        "field_visits" => P(l, "Готовы ли Вы каждый день посещать торговые точки на своей территории?",
            "Har kuni o'z hududingizdagi savdo nuqtalariga borishga tayyormisiz?", "Ҳар куни ўз ҳудудингиздаги савдо нуқталарига боришга тайёрмисиз?"),
        "prev_region" => P(l, "В каких районах или регионах Вы работали раньше?", "Avval qaysi tuman yoki hududlarda ishlagansiz?",
            "Аввал қайси туман ёки ҳудудларда ишлагансиз?"),
        "salary_expectation" => P(l, "Какую зарплату Вы ожидаете?", "Qancha maosh kutyapsiz?", "Қанча маош кутяпсиз?"),
        "start_date" => P(l, "Когда Вы готовы приступить к работе?", "Ishni qachondan boshlashga tayyorsiz?", "Ишни қачондан бошлашга тайёрсиз?"),
        "resume" => P(l, "У Вас есть готовое резюме? Можете отправить его сюда в формате PDF или Word.",
            "Tayyor rezyumeingiz bormi? Uni shu yerga PDF yoki Word formatida yuborishingiz mumkin.",
            "Тайёр резюмейингиз борми? Уни шу ерга PDF ёки Word форматида юборишингиз мумкин."),
        _ => P(l, $"Расскажите, пожалуйста, подробнее о Вашем опыте: {label.ToLowerInvariant()}?", "Tajribangiz haqida batafsilroq aytib bering.",
            "Тажрибангиз ҳақида батафсилроқ айтиб беринг."),
    };

    public static string FileTooBig(CandidateLang l, long maxMb) => P(l,
        $"Файл больше {maxMb} МБ — пришлите, пожалуйста, файл поменьше или PDF.",
        $"Fayl {maxMb} MB dan katta — iltimos, kichikroq fayl yoki PDF yuboring.",
        $"Файл {maxMb} МБ дан катта — илтимос, кичикроқ файл ёки PDF юборинг.");
}

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneBase.Application.Abstractions;
using OneBase.Application.Recruitment.Jobs;
using OneBase.Application.Recruitment.Telegram;
using OneBase.Domain.Recruitment;
using OneBase.Domain.Telegram;
using Xunit;

namespace OneBase.AI.Tests;

/// <summary>Пауза перед ответом AI-рекрутера: законченный вопрос — короче, незаконченная мысль — дольше.</summary>
public class RecruiterBatchRulesTests
{
    [Theory]
    [InlineData("Здравствуйте", 4, 5)]
    [InlineData("Assalomu alaykum", 4, 5)]
    [InlineData("Хотел узнать", 4, 5)]
    [InlineData("У меня опыт 3 года,", 4, 5)]
    [InlineData("Работал агентом и", 4, 5)]
    [InlineData("Сколько платят?", 4, 2)]
    [InlineData("Зарплата?", 4, 2)]
    [InlineData("Maosh qancha?", 4, 2)]
    [InlineData("Я работал агентом три года.", 4, 2)]
    [InlineData("да", 4, 4)]
    [InlineData("Хорошо.", 4, 4)]
    [InlineData("Здравствуйте", 5, 5)]
    [InlineData("Сколько платят?", 0, 0)]
    [InlineData("Здравствуйте", 0, 0)]
    public void Delay_depends_on_whether_the_thought_is_finished(string text, int baseSeconds, int expected) =>
        Assert.Equal(TimeSpan.FromSeconds(expected), RecruiterBatchRules.Delay(text, false, baseSeconds));

    [Fact]
    public void File_waits_the_base_pause_for_a_caption_or_question()
    {
        Assert.Equal(TimeSpan.FromSeconds(4), RecruiterBatchRules.Delay("Вот резюме.", true, 4));
        Assert.Equal(TimeSpan.FromSeconds(4), RecruiterBatchRules.Delay(string.Empty, true, 4));
    }
}

/// <summary>
/// Очередь ходов AI-рекрутера на настоящем PostgreSQL: серия сообщений — один ход и один ответ, повтор доставки, сообщение во время хода,
/// занятый диалог, потерянный ход, повторный запуск после сбоя. Модель и Telegram — подставные.
/// </summary>
public class RecruiterTurnDbTests(DataManagerDb fixture) : IClassFixture<DataManagerDb>
{
    private readonly HrHarness _hr = new(fixture, 9_950_000);

    /// <summary>Понедельник 16.11.2026, 10:00 Ташкента.</summary>
    private static readonly DateTimeOffset T0 = new(2026, 11, 16, 5, 0, 0, TimeSpan.Zero);

    private static string Reply(string text) => $"{{\"action\":\"reply\",\"messages\":[{JsonSerializer.Serialize(text)}]}}";

    private RecruiterTurnOptions Options => fixture.Services.GetRequiredService<RecruiterTurnOptions>();

    private async Task<(IServiceScope Scope, Infrastructure.Persistence.OneBaseDbContext Db)> StartAsync(int batchSeconds)
    {
        var (scope, db) = await _hr.StartAsync();
        fixture.Clock.Now = T0;
        Options.BatchSeconds = batchSeconds;
        Options.BatchMaxSeconds = 12;
        return (scope, db);
    }

    private static Task<List<RecruitmentJob>> TurnJobsAsync(Infrastructure.Persistence.OneBaseDbContext db) =>
        db.RecruitmentJobs.AsNoTracking().Where(j => j.Queue == RecruitmentQueues.Turn).OrderBy(j => j.Id).ToListAsync();

    private static Task<Guid> ConversationAsync(Infrastructure.Persistence.OneBaseDbContext db, HrHarness.Chat chat) =>
        db.TelegramConversations.AsNoTracking().Where(c => c.PeerId == chat.Peer.PeerId).Select(c => c.Id).SingleAsync();

    [PostgresFact]
    public async Task Three_messages_in_a_row_get_one_model_call_and_one_reply()
    {
        var (scope, db) = await StartAsync(4);
        using var _ = scope;
        try
        {
            var chat = _hr.NewChat();
            var calls = fixture.Gateway.Calls.Count;

            await _hr.SayAsync(chat, "Здравствуйте");
            fixture.Clock.Now = T0.AddSeconds(2);
            await _hr.SayAsync(chat, "Хотел узнать про работу");
            fixture.Clock.Now = T0.AddSeconds(4);
            await _hr.SayAsync(chat, "Сколько платят?");

            // Пауза серии: модель ещё не звали, все три сообщения — в одном задании, ход — через 2 с после вопроса.
            Assert.Equal(calls, fixture.Gateway.Calls.Count);
            var job = Assert.Single(await TurnJobsAsync(db));
            Assert.Equal((RecruitmentJobStatus.Pending, 3), (job.Status, RecruiterTurnQueue.Items(job.Payload).Count));
            Assert.Equal(T0.AddSeconds(6), job.RunAfter);
            Assert.Equal(3, await db.TelegramConversationMessages.CountAsync(m => m.Direction == TelegramMessageDirection.In)); // каждое — отдельно

            fixture.Gateway.Script.Enqueue(m =>
            {
                Assert.Contains(m, x => x.Content.Contains("написал 3 сообщ. подряд", StringComparison.Ordinal));
                return Reply("Здравствуйте! Какая работа Вам интересна — агент или водитель?");
            });
            fixture.Clock.Now = T0.AddSeconds(6);
            await HrHarness.TurnsAsync(fixture);

            Assert.Equal(calls + 1, fixture.Gateway.Calls.Count);
            Assert.Single(await HrHarness.SentAsync(db, chat));
            Assert.Equal(RecruitmentJobStatus.Done, Assert.Single(await TurnJobsAsync(db)).Status);
        }
        finally
        {
            Options.BatchSeconds = 0;
        }
    }

    [PostgresFact]
    public async Task Long_series_is_answered_no_later_than_batch_max_after_its_first_message()
    {
        var (scope, db) = await StartAsync(4);
        using var _ = scope;
        try
        {
            var chat = _hr.NewChat();
            foreach (var second in new[] { 0, 4, 8, 11 })
            {
                fixture.Clock.Now = T0.AddSeconds(second);
                await _hr.SayAsync(chat, "Я работал торговым агентом,");
            }

            var job = Assert.Single(await TurnJobsAsync(db));
            Assert.Equal((4, T0.AddSeconds(12)), (RecruiterTurnQueue.Items(job.Payload).Count, job.RunAfter));
        }
        finally
        {
            Options.BatchSeconds = 0;
        }
    }

    [PostgresFact]
    public async Task Repeated_delivery_of_the_same_update_is_one_message_and_one_reply()
    {
        var (scope, db) = await StartAsync(4);
        using var _ = scope;
        try
        {
            var chat = _hr.NewChat();
            await _hr.SayAsync(chat, "Сколько платят?");
            var runAfter = Assert.Single(await TurnJobsAsync(db)).RunAfter;
            fixture.Clock.Now = T0.AddSeconds(1);
            chat.Next--; // тот же update Telegram ещё раз
            await _hr.SayAsync(chat, "Сколько платят?");

            Assert.Equal(1, await db.TelegramConversationMessages.CountAsync(m => m.Direction == TelegramMessageDirection.In));
            var job = Assert.Single(await TurnJobsAsync(db));
            Assert.Equal((1, runAfter), (RecruiterTurnQueue.Items(job.Payload).Count, job.RunAfter)); // повтор не продлевает паузу

            var calls = fixture.Gateway.Calls.Count;
            fixture.Gateway.Script.Enqueue(_ => Reply("Здравствуйте! Какая вакансия Вас интересует?"));
            fixture.Clock.Now = T0.AddSeconds(5);
            await HrHarness.TurnsAsync(fixture);
            Assert.Equal(calls + 1, fixture.Gateway.Calls.Count);
            Assert.Single(await HrHarness.SentAsync(db, chat));
        }
        finally
        {
            Options.BatchSeconds = 0;
        }
    }

    [PostgresFact]
    public async Task Message_written_while_the_model_thinks_drops_the_stale_reply_and_the_next_turn_answers_both()
    {
        var (scope, db) = await StartAsync(0);
        using var _ = scope;
        var chat = _hr.NewChat();
        var calls = fixture.Gateway.Calls.Count;
        fixture.Gateway.Script.Enqueue(_ =>
        {
            // Пока модель думает над первым сообщением, кандидат пишет ещё одно.
            fixture.Clock.Now = T0.AddSeconds(1);
            Assert.True(Task.Run(() => _hr.SayAsync(chat, "И ещё: есть ли развозка до офиса?", drain: false)).Wait(TimeSpan.FromSeconds(30)));
            return Reply("Расскажите, пожалуйста, какая работа Вам интересна?");
        });
        fixture.Gateway.Script.Enqueue(m =>
        {
            Assert.Contains(m, x => x.Content.Contains("написал 2 сообщ. подряд", StringComparison.Ordinal));
            return Reply("Развозки нет, офис рядом с метро. Какая работа Вам интересна — агент или водитель?");
        });

        await _hr.SayAsync(chat, "Сколько платят?");

        Assert.Equal(calls + 2, fixture.Gateway.Calls.Count);
        var sent = Assert.Single(await HrHarness.SentAsync(db, chat)); // устаревший ответ не ушёл, второй ход ответил на оба
        Assert.Contains("агент или водитель", sent, StringComparison.Ordinal);
        Assert.All(await TurnJobsAsync(db), j => Assert.Equal(RecruitmentJobStatus.Done, j.Status));
    }

    [PostgresFact]
    public async Task Busy_conversation_postpones_the_turn_without_spending_an_attempt()
    {
        var (scope, db) = await StartAsync(0);
        using var _ = scope;
        var chat = _hr.NewChat();
        await _hr.HelloAsync(chat);
        var conversation = await ConversationAsync(db, chat);
        var calls = fixture.Gateway.Calls.Count;
        var locks = fixture.Services.GetRequiredService<IConversationLocks>();

        fixture.Clock.Now = T0.AddMinutes(1);
        await using (var held = await locks.TryAcquireAsync(conversation, default))
        {
            Assert.NotNull(held);
            await _hr.SayAsync(chat, "Сколько платят?");
            var job = (await TurnJobsAsync(db))[^1];
            Assert.Equal((RecruitmentJobStatus.Pending, 0, T0.AddMinutes(1) + RecruiterTurnJob.Retry), (job.Status, job.Attempts, job.RunAfter));
            Assert.Equal(calls, fixture.Gateway.Calls.Count);
        }

        fixture.Gateway.Script.Enqueue(_ => Reply("Какая работа Вам интересна — агент или водитель?"));
        fixture.Clock.Now = T0.AddMinutes(1) + RecruiterTurnJob.Retry;
        await HrHarness.TurnsAsync(fixture);
        Assert.Equal(calls + 1, fixture.Gateway.Calls.Count);
        Assert.Equal(2, (await HrHarness.SentAsync(db, chat)).Count);
    }

    [PostgresFact]
    public async Task Sweeper_answers_a_message_whose_turn_was_lost_and_a_rerun_after_a_crash_does_not_reply_twice()
    {
        var (scope, db) = await StartAsync(0);
        using var _ = scope;
        var chat = _hr.NewChat();
        await _hr.HelloAsync(chat);
        var sweeper = scope.ServiceProvider.GetServices<IRecruitmentSweeper>().OfType<RecruiterTurnSweeper>().Single();
        var calls = fixture.Gateway.Calls.Count;

        // Повторный запуск выполненного хода (сервер упал после ответа, до отметки «выполнено») — второго ответа нет, модель не зовём.
        await db.RecruitmentJobs.Where(j => j.Queue == RecruitmentQueues.Turn).ExecuteUpdateAsync(u => u
            .SetProperty(j => j.Status, RecruitmentJobStatus.Pending).SetProperty(j => j.Attempts, 0).SetProperty(j => j.RunAfter, T0));
        await HrHarness.TurnsAsync(fixture);
        Assert.Equal(calls, fixture.Gateway.Calls.Count);
        Assert.Single(await HrHarness.SentAsync(db, chat));

        // Сообщение сохранили, а ход не поставился (сервер остановился между ними): сверка ставит ход без паузы.
        Options.BatchSeconds = 4;
        try
        {
            fixture.Clock.Now = T0.AddMinutes(2);
            await _hr.SayAsync(chat, "Сколько платят?");
            await db.RecruitmentJobs.Where(j => j.Queue == RecruitmentQueues.Turn && j.Status == RecruitmentJobStatus.Pending).ExecuteDeleteAsync();
        }
        finally
        {
            Options.BatchSeconds = 0;
        }

        fixture.Clock.Now = T0.AddMinutes(2).AddSeconds(10);
        Assert.Equal(0, await sweeper.SweepAsync(default)); // ещё рано: кандидат, может, дописывает
        fixture.Clock.Now = T0.AddMinutes(2) + RecruiterTurnSweeper.Grace + TimeSpan.FromSeconds(1);
        Assert.Equal(1, await sweeper.SweepAsync(default));
        fixture.Gateway.Script.Enqueue(_ => Reply("Какая работа Вам интересна — агент или водитель?"));
        await HrHarness.TurnsAsync(fixture);
        Assert.Equal(calls + 1, fixture.Gateway.Calls.Count);
        Assert.Equal(2, (await HrHarness.SentAsync(db, chat)).Count);
        Assert.Equal(0, await sweeper.SweepAsync(default)); // ответили — сверке делать нечего
    }

    [PostgresFact]
    public async Task Conversation_taken_by_hr_gets_no_ai_turn()
    {
        var (scope, db) = await StartAsync(4);
        using var _ = scope;
        try
        {
            var chat = _hr.NewChat();
            await _hr.SayAsync(chat, "Сколько платят?");
            await db.TelegramConversations.Where(c => c.PeerId == chat.Peer.PeerId)
                .ExecuteUpdateAsync(u => u.SetProperty(c => c.Mode, TelegramConversationMode.Manual));
            var calls = fixture.Gateway.Calls.Count;
            fixture.Clock.Now = T0.AddSeconds(5);
            await HrHarness.TurnsAsync(fixture);
            Assert.Equal(calls, fixture.Gateway.Calls.Count);
            Assert.Empty(await HrHarness.SentAsync(db, chat));
        }
        finally
        {
            Options.BatchSeconds = 0;
        }
    }
}

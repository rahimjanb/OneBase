using OneBase.AI.Gateway;
using OneBase.Application.Recruitment;
using OneBase.Application.Recruitment.Telegram;

namespace OneBase.AI.Voice;

/// <summary>
/// Расшифровка голосовых кандидатов (диалоги HR) — тем же распознаванием, что у голоса консультанта (OpenAI audio/transcriptions, ключ из
/// «Настройки → AI»). Подсказка — слова подбора, язык — язык переписки кандидата (узбекский или русский), если он уже понятен. Нет ключа, AI
/// выключен или платные вызовы заблокированы — <see cref="SpeechUnavailableException"/> (HR увидит причину, кандидата попросят написать текстом).
/// </summary>
public sealed class CandidateSpeech(VoiceService voice) : ICandidateSpeech
{
    public const string Prompt =
        "Собеседование, вакансия, резюме, опыт работы, торговый агент, супервайзер, торговые точки, план продаж, KPI, зарплата, сум, Ташкент, " +
        "Самарканд, Бухара, Фергана, Наманган, Андижан, Хорезм, Нукус, ish, vakansiya, suhbat, tajriba, maosh, so'm.";

    public async Task<string> TranscribeAsync(byte[] audio, string mimeType, CandidateLang? language, Guid conversationId, CancellationToken ct)
    {
        var status = await voice.GetStatusAsync(ct);
        if (!status.Ready)
        {
            throw new SpeechUnavailableException(status.Message ?? "Распознавание речи не настроено.");
        }

        var code = language switch
        {
            CandidateLang.Ru => "ru",
            CandidateLang.UzLatn or CandidateLang.UzCyrl => "uz",
            _ => null,
        };
        try
        {
            return await voice.TranscribeAsync(new AiCallContext(null, "recruiter", conversationId, "hr.recruiter.voice"), audio, mimeType, Prompt, code, ct);
        }
        catch (VoiceException ex) when (ex.Status is 400 or 401 or 403 or 413 or 415 || ex.Status is null && ex.Message.Contains("не настроен", StringComparison.Ordinal)
                                                                                         || ex.Message.Contains("не поддерживается", StringComparison.Ordinal))
        {
            throw new SpeechUnavailableException(ex.Message);
        }
    }
}

namespace TrMarket.Logger.Email;

/// <summary>
/// SMTP settings for admin error e-mails, bound from the "Smtp" section.
/// </summary>
/// <remarks>
/// Same shape as MatchForecast's SmtpOptions, so the same Gmail app password and admin addresses can be reused.
/// Disabled by default; when Enabled is true, Host, Username, Password and at least one AdminEmails entry are validated at startup.
/// </remarks>
public sealed class SmtpOptions
{
    public const string Section = "Smtp";

    public bool Enabled { get; set; }
    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string? FromAddress { get; set; }
    public string FromName { get; set; } = "TR Market Events API";
    public string[] AdminEmails { get; set; } = [];

    /// <summary>
    /// The same error (status, exception type, message) is e-mailed at most once in this window.
    /// </summary>
    public int ThrottleMinutes { get; set; } = 30;

    public int TimeoutSeconds { get; set; } = 15;
}

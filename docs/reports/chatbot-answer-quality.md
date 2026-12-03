# Chatbot answer quality test (SDS-258)

**Test:** `ServiceDesk.Tests/ChatbotAnswerQualityTests.cs`
**Measured rule:** `SearchService.ApplyAnswerRule` — the question is split into words (3+ letters, stop words removed); for a one-word question **1**, otherwise **at least 2** words must appear in the article's title / body / category. Only published articles are searched.

**Knowledge base:** the 4 articles in the development data (`DevDataSeeder`) + "Outlook'ta e-posta gönderilemiyor" (Cannot send email in Outlook) + "Disk temizliği" (Disk cleanup) in draft status.

> The questions and articles are in Turkish because the chatbot answers in Turkish; English glosses are given in parentheses.

## Results

| # | Question | Expected article | First result | Result |
|---|---|---|---|---|
| 1 | VPN bağlantım sürekli kopuyor (my VPN connection keeps dropping) | VPN bağlantı sorunları (VPN connection problems) | VPN bağlantı sorunları | TP |
| 2 | vpn | VPN bağlantı sorunları | VPN bağlantı sorunları | TP |
| 3 | kağıt sıkışması nasıl giderilir (how to clear a paper jam) | Yazıcı kağıt sıkışması giderme (Clearing a printer paper jam) | Yazıcı kağıt sıkışması giderme | TP |
| 4 | şifremi unuttum (I forgot my password) | Şifre sıfırlama adımları (Password reset steps) | Şifre sıfırlama adımları | TP |
| 5 | yeni şifre oluşturma (creating a new password) | Şifre sıfırlama adımları | Şifre sıfırlama adımları (+1 extra result) | TP |
| 6 | değişiklik talebi açmak istiyorum (I want to open a change request) | Değişiklik talebi nasıl açılır (How to open a change request) | Değişiklik talebi nasıl açılır | TP |
| 7 | outlook e-posta gönderemiyorum (I can't send email in Outlook) | Outlook'ta e-posta gönderilemiyor | Outlook'ta e-posta gönderilemiyor | TP |
| 8 | Yazıcıda kağıt sıkıştı (paper jammed in the printer) | Yazıcı kağıt sıkışması giderme | (no answer) | **FN** |
| 9 | şifre nasıl değiştirilir (how to change a password) | Şifre sıfırlama adımları | (no answer) | **FN** |
| 10 | kablo bağlantı noktası kırıldı (the cable port broke) | — | VPN bağlantı sorunları | **FP** |
| 11 | internet çok yavaş (internet is very slow) | — | (no answer) | TN |
| 12 | ekran kartı bozuldu (graphics card broke) | — | (no answer) | TN |
| 13 | toplantı odası rezervasyonu (meeting room booking) | — | (no answer) | TN |
| 14 | disk temizliği nasıl yapılır (how to do disk cleanup) | — (draft article) | (no answer) | TN |
| 15 | talep durumu nedir (what is the request status) | — | (no answer) | TN |

TP: true positive · TN: true negative · FP: false positive · FN: false negative

## Summary

| | Count |
|---|---|
| True positive | 7 |
| True negative | 5 |
| False positive | 1 |
| False negative | 2 |
| **Accuracy** | 12 / 15 (80%) |
| Precision | 7 / 8 (87.5%) |
| Recall | 7 / 9 (77.8%) |

## Recorded errors

**FN-1 — "Yazıcıda kağıt sıkıştı"**
The search checks whether the word appears in the article *as is*. Because "yazıcıda" and "sıkıştı" carry suffixes, they don't match "yazıcı" and "sıkışması"; only "kağıt" matches (1 < 2). The same question in root form ("yazıcı kağıt sıkıştı") finds the right article.

**FN-2 — "şifre nasıl değiştirilir"**
"nasıl" (how) is a stop word; of the remaining two words only "şifre" (password) appears in the article. Since the threshold is 2, no answer is given; the question goes to the "Unanswered questions" list.

**FP-1 — "kablo bağlantı noktası kırıldı"**
"kablo" (cable) appears in the body of the VPN article ("try directly with a cable") and "bağlantı" (connection) in its title, so the two-word threshold is passed and the VPN article is suggested for a hardware failure question.

**Extra result (question 5):** for "yeni şifre oluşturma" the Outlook article also comes second ("yeniden" ⊃ "yeni", "şifrenizi" ⊃ "şifre"). Since the first result is correct it was counted as TP.

## Evaluation

- Threshold 2 keeps false positives low (1 in 15 questions). Lowering it to 1 would fix FN-2, but questions with a single common word such as "internet çok yavaş", "ekran kartı bozuldu" would also get unrelated articles.
- The source of the false negatives is Turkish suffixes. Stemming or SQL Server full-text search would reduce this problem; it was not applied because full-text is not installed on LocalDB at the moment (see `SearchRanking.cs`).
- The AI mode does not change this decision: the model only receives the articles found by this rule as context. In cases like FP-1 the system prompt asks the model not to use the unrelated article and to say "I couldn't find information".
- If the threshold or scoring rule changes, the test reports by name which question's result changed; this table and the expectations in the test must be updated together.

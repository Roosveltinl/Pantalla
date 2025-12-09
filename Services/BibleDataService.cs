using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using pantalla.Models;

namespace pantalla.Services
{
    public class BibleDataService
    {
        private readonly IList<ChapterVerse> _verses;
        private readonly IList<ChapterGroup> _chapters;
        private readonly Dictionary<string, ChapterGroup> _chapterLookup;

        private BibleDataService(IList<ChapterVerse> verses, IList<ChapterGroup> chapters, Dictionary<string, ChapterGroup> chapterLookup)
        {
            _verses = verses;
            _chapters = chapters;
            _chapterLookup = chapterLookup;
        }

        public IList<ChapterGroup> Chapters
        {
            get { return _chapters; }
        }

        public static BibleDataService LoadFromCsv(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentException("File path cannot be null or empty.", "filePath");
            }

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("Could not locate the bible data file.", filePath);
            }

            string csvContent = ReadAllTextWithEncodingFallback(filePath);
            var verses = new List<ChapterVerse>();
            using (var reader = new StringReader(csvContent))
            {
                reader.ReadLine(); // Skip header
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrEmpty(line))
                    {
                        continue;
                    }

                    IList<string> parts = SplitCsvLine(line);
                    if (parts.Count < 4)
                    {
                        continue;
                    }

                    string book = parts[0].Trim();
                    int chapter;
                    int verseNumber;
                    if (!int.TryParse(parts[1], out chapter))
                    {
                        continue;
                    }
                    if (!int.TryParse(parts[2], out verseNumber))
                    {
                        continue;
                    }

                    string content = parts[3].Trim();
                    verses.Add(new ChapterVerse
                    {
                        BookName = book,
                        ChapterNumber = chapter,
                        VerseNumber = verseNumber,
                        VerseContent = content
                    });
                }
            }

            var chapterLookup = new Dictionary<string, ChapterGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (ChapterVerse verse in verses)
            {
                string key = BuildChapterKey(verse.BookName, verse.ChapterNumber);
                ChapterGroup chapterGroup;
                if (!chapterLookup.TryGetValue(key, out chapterGroup))
                {
                    chapterGroup = new ChapterGroup
                    {
                        BookName = verse.BookName,
                        ChapterNumber = verse.ChapterNumber
                    };
                    chapterLookup[key] = chapterGroup;
                }

                chapterGroup.Verses.Add(verse);
            }

            foreach (ChapterGroup chapter in chapterLookup.Values)
            {
                chapter.Verses.Sort((left, right) => left.VerseNumber.CompareTo(right.VerseNumber));
            }

            IList<ChapterGroup> orderedChapters = chapterLookup.Values
                .OrderBy(c => c.BookName)
                .ThenBy(c => c.ChapterNumber)
                .ToList();

            return new BibleDataService(verses, orderedChapters, chapterLookup);
        }

        public IList<ChapterGroup> FindChapters(string query, int maxResults)
        {
            if (string.IsNullOrEmpty(query))
            {
                return new List<ChapterGroup>();
            }

            string normalized = Normalize(query);
            var matches = _chapters
                .Where(c => Normalize(c.DisplayText).StartsWith(normalized, StringComparison.OrdinalIgnoreCase))
                .Take(maxResults)
                .ToList();

            return matches;
        }

        public ChapterGroup GetChapter(string bookName, int chapterNumber)
        {
            string key = BuildChapterKey(bookName, chapterNumber);
            ChapterGroup group;
            return _chapterLookup.TryGetValue(key, out group) ? group : null;
        }

        private static string Normalize(string value)
        {
            return value == null ? string.Empty : value.Trim();
        }

        private static string BuildChapterKey(string bookName, int chapterNumber)
        {
            return string.Format("{0}|{1}", bookName, chapterNumber);
        }

        private static IList<string> SplitCsvLine(string line)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(line))
            {
                return result;
            }

            var current = new StringBuilder();
            bool insideQuotes = false;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];

                if (c == '\"')
                {
                    if (insideQuotes && i + 1 < line.Length && line[i + 1] == '\"')
                    {
                        current.Append('\"');
                        i++;
                    }
                    else
                    {
                        insideQuotes = !insideQuotes;
                    }
                    continue;
                }

                if (c == ',' && !insideQuotes)
                {
                    result.Add(current.ToString());
                    current.Length = 0;
                }
                else
                {
                    current.Append(c);
                }
            }

            result.Add(current.ToString());
            return result;
        }

        private static string ReadAllTextWithEncodingFallback(string filePath)
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            string utf8Text = Encoding.UTF8.GetString(bytes);

            if (utf8Text.IndexOf('\uFFFD') < 0)
            {
                return utf8Text;
            }

            string latinText = Encoding.GetEncoding(1252).GetString(bytes);
            int utf8ReplacementCount = CountReplacementCharacters(utf8Text);
            int latinReplacementCount = CountReplacementCharacters(latinText);

            return latinReplacementCount < utf8ReplacementCount ? latinText : utf8Text;
        }

        private static int CountReplacementCharacters(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            int count = 0;
            foreach (char ch in text)
            {
                if (ch == '\uFFFD')
                {
                    count++;
                }
            }
            return count;
        }
    }
}

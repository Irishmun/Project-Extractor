using iText.Forms;
using iText.Kernel.Pdf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

#if DEBUG
using System.Diagnostics;
#endif

namespace PdfFormFiller
{
    internal class PdfData
    {
        const string DATE_REGEX = @"[0-9]{1,2}(-|/)[0-9]{1,2}(-|/)[0-9]{2,4}";
        public const string VARYING_SPECIAL = "<d>";
        //TODO:Fix Alias search
        const string KEYWORD_FILE_TXT = @"Resources\Keywords.psv", KEYWORD_FILE_MD = @"Resources\Keywords-md.psv";
        static readonly string EXE_PATH = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        static readonly string OUTPUT_DIRECTORY = Path.Combine(EXE_PATH, "Filled");
        /// <summary>Pdf keywords and the <see cref="_projectKeywords"/> that they have to fill </summary>
        private Dictionary<string, byte> _formKeys;
        private ProjectKeyword[] _projectKeywords;
        private bool _usedMarkdownLast = false;

        /// <summary>Parses Project Keyword file</summary>
        /// <param name="path">path to file</param>
        public bool TryFillForm(string pdfPath, string projectPath, bool useAltFormKeys, out string outputPath)
        {
            outputPath = string.Empty;
            if (File.Exists(pdfPath) == false || File.Exists(projectPath) == false)
            { return false; }
            string fileExtension = Path.GetExtension(projectPath);
            bool isMarkdown = fileExtension.Equals(".md", StringComparison.OrdinalIgnoreCase) || fileExtension.Equals(".markdown", StringComparison.OrdinalIgnoreCase);
            string[] fields = ReadFormFields(pdfPath);

            if (_projectKeywords == null || (_usedMarkdownLast && isMarkdown == false) || (!_usedMarkdownLast && isMarkdown == true))
            {
                ParseKeywordFile(isMarkdown);
                _usedMarkdownLast = isMarkdown;
            }

            if (_projectKeywords.Length == 0)//no keys, can't fill anything
            { return false; }
            PdfDocument doc = OpenDoc(pdfPath, out PdfAcroForm form, out outputPath, Path.GetFileNameWithoutExtension(projectPath));
            if (doc == null)
            { return false; }

            string[] lines = File.ReadAllLines(projectPath);
            if (isMarkdown && TryGetMarkdownTitle(lines[0], out string projectName))
            {
                form.GetField("Projectnaam").SetValue(projectName);
            }
            else if (TryGetProjectNumber(lines[0], out string projectNum, out int index))
            {
                form.GetField("Projectnummer").SetValue(projectNum);
                form.GetField("Projectnaam").SetValue(lines[0].Substring(index).Trim(' ', '-'));
            }

            ProjectKeyword currentKey;
            for (int i = 0; i < lines.Length; i++)
            {
                if (!StartsWithKeyOrAlias(lines[i], form, out ProjectKeyword key))
                //if (startsWithKeyword(lines[i], out ProjectKeyword key))
                { continue; }
                currentKey = key;
                if (key.UseInDocument == false)
                { continue; }
                if (key.IsNumberedForm == false)
                {//write all lines untill next key is found
                    StringBuilder str = new StringBuilder();
                    if (key.ValueAfterKey)
                    {
                        string value = lines[i].Substring(key.Keyword.Length);
                        if (key.HasDateValue && TryGetDateString(lines[i], string.Empty, out string date, out _))
                        {
                            value = date;
                        }
                        str.Append(value.Trim().Trim('`'));
                    }
                    else
                    {

                        int j;
                        for (j = i + 1; j < lines.Length; j++)
                        {
                            string nextLine = lines[j];
                            if (StartsWithKeyOrAlias(nextLine, form, out ProjectKeyword newKey) && !newKey.JustRemove)
                            //if (startsWithKeyword(lines[j], out _))
                            {
                                break;
                            }
                            if (newKey.JustRemove)//"remove" current line, but keep going
                            {
                                continue;
                            }
                            nextLine = Regex.Replace(nextLine, @"([*]+)", string.Empty);
                            str.AppendLine(nextLine.Trim('`'));
                        }
                        i = j - 1;//next line has key, so don't skip it
                    }
                    //fill key
#if DEBUG
                    Debug.WriteLine($"filling \"{key.FormKey}\" with: {str.ToString().Trim()}");
#endif
                    if (HasField(form, key.FormKey, useAltFormKeys, key.AltFormKey))
                    {
                        //TODO: fix nullrefexception caused by altkey
                        string keyString = key.FormKey;
                        if (useAltFormKeys && !string.IsNullOrWhiteSpace(key.AltFormKey))
                        {
                            keyString = key.AltFormKey;
                        }
                        iText.Forms.Fields.PdfFormField field = form.GetField(keyString);
                        string prevContent = field.GetValueAsString().Trim();
                        field.SetValue((prevContent + " " + str.ToString().Trim()).Trim());
                    }
                    continue;
                }

                i += 1;//current line has keyword, won't have date
                int num = 1;
                for (int tries = 1; tries < 100; tries++)//should not even reach 100
                {
                    //TODO: rework to search for next line with date before incrementing num
                    string keyString = key.FormKey + num.ToString();
                    string dateString = key.DateKey + num.ToString();
                    //if (!fields.Contains(keyString) || StartsWithKeyOrAlias(lines[i], form, out _))
                    if (!fields.Contains(keyString) || startsWithKeyword(lines[i], out _))
                    { break; }
                    if (key.HasDateValue == true)
                    {//get date and put that in date field
                     //get date value as separate string, put it in DateKey field
                        if (TryGetDateString(lines[i], lines[i + 1], out string date, out string content))
                        {//safest
                            i++;
#if DEBUG
                            Debug.WriteLine($"filling \"{keyString}\" with: {content} and \"{dateString}\" with: {date}");
#endif  
                            form.GetField(keyString).SetValue(content.Trim('|'));
                            form.GetField(dateString).SetValue(date);
                            num++;
                        }
                    }
                    else
                    {//write whole line
#if DEBUG
                        Debug.WriteLine($"filling \"{key.FormKey + num.ToString()}\" with: {lines[i]}");
#endif
                        form.GetField(key.FormKey).SetValue(lines[i].Trim());
                    }
                    i += 1;
                }
                i -= 1;
                continue;
            }
            doc.Close();
            return true;

            bool StartsWithKeyOrAlias(string line, PdfAcroForm pdfForm, out ProjectKeyword key)
            {//TODO: fix this, still not working as desired
                bool starts, possible;
                starts = startsWithKeyword(line, out key);
                if (starts)
                {
                    iText.Forms.Fields.PdfFormField field;
                    if (HasField(pdfForm, key.FormKey, useAltFormKeys, key.AltFormKey))
                    {
                        if (useAltFormKeys && !string.IsNullOrWhiteSpace(key.AltFormKey))
                        {
                            field = pdfForm.GetField(key.AltFormKey);
                        }
                        else
                        {
                            field = pdfForm.GetField(key.FormKey);
                        }

                        if (field != null && string.IsNullOrWhiteSpace(field.GetValueAsString()))
                        {
                            return starts;
                        }
                    }
                    possible = getAlias(key.Alias, out ProjectKeyword possibleKey);
                    if (HasField(pdfForm, possibleKey.FormKey, useAltFormKeys, possibleKey.AltFormKey))
                    {
                        if (useAltFormKeys && !string.IsNullOrWhiteSpace(possibleKey.AltFormKey))
                        {
                            field = pdfForm.GetField(possibleKey.AltFormKey);
                        }
                        else
                        {
                            field = pdfForm.GetField(possibleKey.FormKey);
                        }

                        if (field != null && string.IsNullOrWhiteSpace(field.GetValueAsString()))
                        {
                            key = possibleKey;
                            return possible;
                        }
                    }
                }
                return starts;
            }
            bool getAlias(string alias, out ProjectKeyword key)
            {
                if (string.IsNullOrWhiteSpace(alias))
                {
                    key = ProjectKeyword.BLANK_KEYWORD;
                    return false;
                }
                return startsWithKeyword(alias, out key);
            }
            bool startsWithKeyword(string line, out ProjectKeyword key) => StartsWithProperty(x => x.Keyword, line, out key);
            bool startsWithAlias(string line, out ProjectKeyword key) => StartsWithProperty(x => x.Alias, line, out key);
            bool StartsWithProperty(Func<ProjectKeyword, string> property, string line, out ProjectKeyword key)
            {
                key = ProjectKeyword.BLANK_KEYWORD;
                bool found = false;
                foreach (ProjectKeyword item in _projectKeywords)
                {
                    if (string.IsNullOrWhiteSpace(property(item)))
                    { continue; }
                    if (line.StartsWith(property(item), StringComparison.OrdinalIgnoreCase) ||
                    (item.HasRegex == true && Regex.IsMatch(line, property(item))))
                    {
                        found = true;
                        if (property(item).Length > property(key).Length)
                        { key = item; }
                    }
                }
                return found;
            }
            bool TryGetDateString(string line, string nextLine, out string date, out string content)
            {
                Match match = Regex.Match(line, DATE_REGEX);
                date = content = string.Empty;
                if (match.Success == true)
                {//safest
                    date = match.Value;
                    content = line.Substring(0, match.Index).Trim();
                    if (!string.IsNullOrWhiteSpace(nextLine) && !Regex.IsMatch(nextLine, DATE_REGEX))
                    {//not empty, but also not a date. Add to this sentence
                        content += " " + nextLine.Trim();
                    }
                }
                return match.Success;
            }
        }

        public bool FillFormsWithNames(string pdfPath, out string outputPath)
        {
            outputPath = string.Empty;
            if (File.Exists(pdfPath) == false)
            { return false; }
            string[] fields = ReadFormFields(pdfPath);
            PdfDocument doc = OpenDoc(pdfPath, out PdfAcroForm form, out outputPath, Path.GetFileNameWithoutExtension(pdfPath) + "-fieldnames");
            if (doc == null)
            { return false; }
            foreach (string field in fields)
            {
                form.GetField(field).SetValue(field);
                //LB_FormContents.Items.Add($"{field.Key}   |   {field.Value.GetValueAsString()}");
            }
            doc.Close();
            return true;

        }
        public static void CreateOutputDir()
        {
            if (Directory.Exists(OUTPUT_DIRECTORY) == false)
            {
                Directory.CreateDirectory(OUTPUT_DIRECTORY);
            }
        }

        internal void ParseKeywordFile(bool useMarkdown)
        {
            string path = Path.Combine(EXE_PATH, useMarkdown ? KEYWORD_FILE_MD : KEYWORD_FILE_TXT);
            if (File.Exists(path) == false)
            { return; }
            string[] lines = File.ReadAllLines(path);
            List<ProjectKeyword> keywords = new List<ProjectKeyword>();

            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].StartsWith(";;"))//comment
                { continue; }
                if (ProjectKeyword.TryParse(lines[i], out ProjectKeyword proj))
                {
                    keywords.Add(proj);
                }
            }
            _projectKeywords = keywords.ToArray();
        }
        internal IDictionary<string, iText.Forms.Fields.PdfFormField> ReadFormFieldsDictionary(string path)
        {
            try
            {
                PdfDocument doc = OpenDoc(path, out PdfAcroForm form, out _, withWriter: false);
                if (doc == null || form == null)
                { return null; }
                IDictionary<string, iText.Forms.Fields.PdfFormField> fields = form.GetFormFields();
                doc.Close();
                return fields;
            }
            catch (Exception)
            { }
            return null;
        }
        internal string[] ReadFormFields(string path)
        {
            return ReadFormFieldsDictionary(path).Keys.ToArray();
        }

        private bool TryGetMarkdownTitle(string line, out string projectName)
        {
            projectName = line;
            Match m = Regex.Match(line, @"^((# WBSO-aanvraag)|(# Projectformulier WBSO)) (\d*\s*)–");//get start of title
            if (!m.Success)
            { return false; }

            projectName = line.Substring(m.Index + m.Length).Trim();
            return true;
        }

        private bool TryGetProjectNumber(string line, out string number, out int longestLength)
        {
            longestLength = 0;
            number = line;
            Match m = Regex.Match(line, @"^(Project )?(([0-9]+[ .-:])*)");//get full length if needed
            if (!m.Success)
            { return false; }

            number = m.Value.Trim(' ', '.', '-', ':');
            longestLength = m.Length;
            return true;
        }

        private bool HasField(PdfAcroForm form, string field, bool useAltIfAvailable, string altField = "")
        {
            if (useAltIfAvailable && !string.IsNullOrWhiteSpace(altField))
            {
                return form.GetField(altField) != null;
            }
            return form.GetField(field) != null;
        }

        private PdfDocument OpenDoc(string path, out PdfAcroForm form, out string outputPath, string filledName = "filled", bool unethicalReading = true, bool withWriter = true)
        {
            try
            {
                FileInfo inf = new FileInfo(path);
                PdfReader read = new PdfReader(inf);
                read.SetUnethicalReading(unethicalReading);
                filledName = string.Join('_', filledName.Split(Path.GetInvalidPathChars()));
                outputPath = Path.Combine(OUTPUT_DIRECTORY, $"{filledName}.pdf");
                PdfDocument doc;
                if (withWriter == true)
                { doc = new PdfDocument(read, new PdfWriter(outputPath)); }
                else
                { doc = new PdfDocument(read); }
                form = PdfAcroForm.GetAcroForm(doc, false);
                return doc;
            }
            catch (Exception)
            {
                form = null;
                outputPath = string.Empty;
                return null;
            }
        }

        public string OutputDirectory => OUTPUT_DIRECTORY;
    }
}

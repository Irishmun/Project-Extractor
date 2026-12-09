using System;
using System.Collections.Generic;

namespace PdfFormFiller
{
    internal struct ProjectKeyword
    {
        public static ProjectKeyword BLANK_KEYWORD = new ProjectKeyword();

        //the document's keyword to assign 
        private string _keyword;
        //is this keyword represented by a regex expression?
        private bool _hasRegex;
        //use this keyword in the document? if false, all but this and 'keyword' are ignored
        private bool _useInDocument;
        //should this keyword, if found, simply be removed without closing previous keyword
        private bool _justRemove;
        //is the value of this keyword directly after the key?
        private bool _valueAfterKey;
        //form field name. if 'numberedForm' is true, remove number suffix
        private string _formKey;
        //an alternative form field name
        private string _altFormKey;
        //how important this one is over other ones with the same key
        private int _priority;
        //alternative name for this field, used if the actual field is filled in
        private string _alias;
        //is the form field numbered? ("field.1, field.2, etc.") Makes each newline increase the number
        private bool _isNumberedForm;
        //does the form field have a date value
        private bool _hasDateValue;
        //form key for the date (also uses numberedForm)
        private string _dateKey;

        public ProjectKeyword()
        {
            _keyword = string.Empty;
            _hasRegex = false;
            _useInDocument = false;
            _justRemove = false;
            _valueAfterKey = false;
            _priority = -1;
            _alias = string.Empty;
            _formKey = string.Empty;
            _altFormKey = string.Empty;
            _isNumberedForm = false;
            _hasDateValue = false;
            _dateKey = string.Empty;
        }
        public ProjectKeyword(string keyword, bool hasRegex, bool justRemove) : this()
        {
            _keyword = keyword;
            _hasRegex = hasRegex;
            _useInDocument = false;
            _justRemove = justRemove;
        }
        public ProjectKeyword(string keyword, bool hasRegex, bool useInDocument, bool justRemove, bool valueAfterKey, string formKey, string altFormKey, int priority, string alias, bool isNumberedForm, bool hasDateValue, string dateKey)
        {
            _keyword = keyword;
            _hasRegex = hasRegex;
            _useInDocument = useInDocument;
            _justRemove = justRemove;
            _valueAfterKey = valueAfterKey;
            _formKey = formKey;
            _altFormKey = altFormKey;
            _priority = priority;
            _alias = alias;
            _isNumberedForm = isNumberedForm;
            this._hasDateValue = hasDateValue;
            _dateKey = dateKey;
        }

        /// <summary>Parses given string to <see cref="ProjectKeyword"/></summary>
        /// <param name="text">text to parse</param>
        /// <returns>ProjectKeyword if can parse</returns>
        /// <exception cref="FormatException"></exception>
        public static ProjectKeyword ParseLine(string text) => TryParse(text, out ProjectKeyword proj) ? proj : throw new FormatException("Unable to parse text.");
        /// <summary>Try to parse given string to <see cref="ProjectKeyword"/>.</summary>
        /// <param name="text">text to parse.</param>
        /// <param name="proj"><see cref="ProjectKeyword"/> that has been parsed. returns empty if false.</param>
        /// <returns>true if able to parse, false if not.</returns>
        public static bool TryParse(string text, out ProjectKeyword proj)
        {
            const int fullLenght = 12, shortLength = 4;
            const int keywordInd = 0,
                      hasRegexInd = keywordInd + 1,
                      useInDocInd = hasRegexInd + 1,
                      justRemoveInd = useInDocInd + 1,
                      valueAfterInd = justRemoveInd + 1,
                      formKeyInd = valueAfterInd + 1,
                      altKeyInd = formKeyInd + 1,
                      priorityInd = altKeyInd + 1,
                      aliasInd = priorityInd + 1,
                      isNumberedInd = aliasInd + 1,
                      hasDateValueInd = isNumberedInd + 1,
                      dateKeyInd = hasDateValueInd + 1;
            //keyword|useInDocument|formKey|priority|Alias|isNumberedForm|hasDateValue|dateKey
            proj = ProjectKeyword.BLANK_KEYWORD;
            if (text.IndexOf('|') < 0)
            { return false; }
            string[] values;
            if (text.StartsWith("\""))//special case of text with pipes
            {
                bool ignorePipe = false;
                string word = string.Empty;

                List<string> divided = new List<string>();
                foreach (char c in text)
                {
                    if (c == '|' &&
                        !ignorePipe)
                    {
                        divided.Add(word);
                        word = string.Empty;
                    }
                    else if (c == '"')
                    {
                        ignorePipe = !ignorePipe;
                    }
                    else
                    {
                        word += c;
                    }
                }
                divided.Add(word);

                values = divided.ToArray();

                //values = values.Where(x => !string.IsNullOrEmpty(x)).ToArray();
            }
            else
            {
                values = text.Split('|', StringSplitOptions.TrimEntries);
            }

            if (values.Length < fullLenght && values.Length != shortLength)//consider corrupt, don't parse
            { return false; }

            bool hasRegex, justRemove;
            if (values.Length == shortLength)//don't use in document
            {
                bool.TryParse(values[hasRegexInd], out hasRegex);
                bool.TryParse(values[justRemoveInd], out justRemove);
                proj = new ProjectKeyword(values[0], hasRegex, justRemove);
                return true;
            }

            if (bool.TryParse(values[hasRegexInd], out hasRegex) &&
                bool.TryParse(values[useInDocInd], out bool useInDoc) &&
                bool.TryParse(values[justRemoveInd], out justRemove) &&
                bool.TryParse(values[valueAfterInd], out bool valueAfterKey) &&
                int.TryParse(values[priorityInd], out int priority) &&
                bool.TryParse(values[isNumberedInd], out bool isNumbered) &&
                bool.TryParse(values[hasDateValueInd], out bool hasDate))
            {
                proj = new ProjectKeyword(values[keywordInd], hasRegex, useInDoc, justRemove, valueAfterKey, values[formKeyInd], values[altKeyInd], priority, values[aliasInd], isNumbered, hasDate, values[dateKeyInd]);
                return true;
            }

            return false;
        }

        /// <summary>Converts this <see cref="ProjectKeyword"/> to a data string, values separated by '|'</summary>
        /// <returns>string of all values if <see cref="UseInDocument"/> is true. Otherwise, returns string of <see cref="Keyword"/> and <see cref="UseInDocument"/></returns>
        public string ToDataString()
        {
            if (UseInDocument == true)
            {
                return $"{_keyword}|{_useInDocument}|{_formKey}|{_altFormKey}|{_priority}|{_alias}|{_isNumberedForm}|{_hasDateValue}|{_dateKey}";
            }
            return $"{_keyword}|{_useInDocument}";
        }

        /// <summary>the document's keyword to assign to the field.</summary>
        public string Keyword { get => _keyword; set => _keyword = value; }
        /// <summary>is this keyword represented by a regex expression?</summary>
        public bool HasRegex { get => _hasRegex; set => _hasRegex = value; }
        /// <summary>use this keyword in the document? if false, all but this and 'keyword' are ignored.</summary>
        public bool UseInDocument { get => _useInDocument; set => _useInDocument = value; }
        /// <summary>should this keyword, if found, simply be removed without closing previous keyword</summary>
        public bool JustRemove { get => _justRemove; set => _justRemove = value; }
        /// <summary>is the value of this keyword directly after the key?</summary>
        public bool ValueAfterKey { get => _valueAfterKey; set => _valueAfterKey = value; }
        /// <summary>form field name. if 'numberedForm' is true, remove number suffix</summary>
        public string FormKey { get => _formKey; set => _formKey = value; }
        /// <summary>an alternative form field name</summary>
        public string AltFormKey { get => _altFormKey; set => _altFormKey = value; }
        /// <summary>how important this one is over other ones with the same key</summary>
        public int Priority { get => _priority; set => _priority = value; }
        /// <summary>alternative name for this field, used if the actual field is filled in</summary>
        public string Alias { get => _alias; set => _alias = value; }
        /// <summary>is the form field numbered? ("field.1, field.2, etc.") Makes each newline increase the number</summary>
        public bool IsNumberedForm { get => _isNumberedForm; set => _isNumberedForm = value; }
        /// <summary>does the form field have a date value</summary>
        public bool HasDateValue { get => _hasDateValue; set => _hasDateValue = value; }
        /// <summary>form key for the date (also uses numberedForm)</summary>
        public string DateKey { get => _dateKey; set => _dateKey = value; }

    }
}
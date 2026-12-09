namespace SalesApp.Services
{
    public class AutoMappingService : IAutoMappingService
    {
        // Define mapping rules for different entity types
        private readonly Dictionary<string, Dictionary<string, string[]>> _mappingRules = new()
        {
            ["Contract"] = new Dictionary<string, string[]>
            {
                ["ContractNumber"] = new[] { "contract number", "contract_number", "contractnumber", "number", "contract #", "contract#", "contrato" },
                ["UserEmail"] = new[] { "user email", "useremail", "user_email" },
                ["TotalAmount"] = new[] { "total amount", "totalamount", "total_amount", "amount", "value", "price", "valor", "credito venda", "crédito venda", "total", "total amount" },
                ["GroupId"] = new[] { "group id", "groupid", "group_id", "group", "team id", "teamid", "grupo" },
                ["Status"] = new[] { "status", "state", "contract status", "contract_status" },
                ["SaleStartDate"] = new[] { "start date", "startdate", "start_date", "sale start", "contract start", "begin date", "data da venda", "data venda" },
                ["SaleEndDate"] = new[] { "end date", "enddate", "end_date", "sale end", "contract end", "finish date" },
                ["PvId"] = new[] { "pv id", "pvid", "pv_id", "point of sale", "código pv", "codigo pv" },
                ["PvName"] = new[] { "pv name", "pvname", "point of sale name", "pv", "nome pv" },
                ["Quota"] = new[] { "quota" },
                ["Version"] = new[] { "version", "versão", "versao" },
                ["ContractType"] = new[] { "contract type", "contracttype", "contract_type", "type", "tipo" },
                ["CustomerName"] = new[] { "customer name", "customername", "customer_name", "client name", "clientname", "nome do cliente", "nome cliente", "cliente" },
                ["SellerName"] = new[] { "consultor", "consultar", "vendedor", "comissionado", "vendedor(a)", "consultor(a)", "comissionada", "name", "nome" },
                ["MatriculaNumber"] = new[] { "matrícula", "matricula", "enrollment", "mat", "matriculanumber" }
            },
            ["User"] = new Dictionary<string, string[]>
            {
                ["Name"] = new[] { "name", "first name", "firstname", "user name", "username" },
                ["Email"] = new[] { "email", "e-mail", "email address", "mail" },
                ["RoleId"] = new[] { "role id", "roleid", "role_id", "role" },
                ["SendEmail"] = new[] { "send email", "sendemail", "send_email", "send-email", "sendmail", "send mail" },
                ["Password"] = new[] { "password", "senha" }
            }
        };

        public Dictionary<string, string> SuggestMappings(List<string> sourceColumns, string entityType, List<string>? templateFields = null)
        {
            var mappings = new Dictionary<string, string>();
            
            // First priority: Exact case-insensitive matching with template fields
            if (templateFields != null && templateFields.Any())
            {
                foreach (var sourceColumn in sourceColumns)
                {
                    var exactMatch = templateFields.FirstOrDefault(tf => 
                        string.Equals(tf, sourceColumn, StringComparison.OrdinalIgnoreCase));
                    
                    if (exactMatch != null)
                    {
                        mappings[sourceColumn] = exactMatch;
                    }
                }
            }
            
            // Second priority: Pattern matching for unmapped columns
            if (!_mappingRules.ContainsKey(entityType))
            {
                return mappings;
            }

            var rules = _mappingRules[entityType];
            
            foreach (var sourceColumn in sourceColumns)
            {
                // Skip if already mapped by exact match
                if (mappings.ContainsKey(sourceColumn))
                {
                    continue;
                }
                
                var normalizedSource = NormalizeColumnName(sourceColumn);
                
                foreach (var (targetField, patterns) in rules)
                {
                    // Skip if templateFields was provided and does not include this target field
                    if (templateFields != null && templateFields.Any() &&
                        !templateFields.Any(tf => string.Equals(tf, targetField, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    // Skip if this target field is already mapped to another source column
                    if (mappings.ContainsValue(targetField))
                    {
                        continue;
                    }
                    
                    if (patterns.Any(pattern => NormalizeColumnName(pattern) == normalizedSource))
                    {
                        mappings[sourceColumn] = targetField;
                        break;
                    }
                }
            }

            return mappings;
        }

        public Dictionary<string, string> ApplyTemplateMappings(Dictionary<string, string> templateMappings, List<string> sourceColumns)
        {
            var mappings = new Dictionary<string, string>();
            
            foreach (var sourceColumn in sourceColumns)
            {
                // Try exact match first
                if (templateMappings.ContainsKey(sourceColumn))
                {
                    mappings[sourceColumn] = templateMappings[sourceColumn];
                    continue;
                }
                
                // Try case-insensitive match
                var matchingKey = templateMappings.Keys.FirstOrDefault(k => 
                    string.Equals(k, sourceColumn, StringComparison.OrdinalIgnoreCase));
                    
                if (matchingKey != null)
                {
                    mappings[sourceColumn] = templateMappings[matchingKey];
                }
            }

            return mappings;
        }

        private string NormalizeColumnName(string columnName)
        {
            if (string.IsNullOrEmpty(columnName)) return "";

            // Remove Byte Order Mark (BOM) if present
            if (columnName.StartsWith("\uFEFF"))
                columnName = columnName.Substring(1);

            return RemoveAccents(columnName)
                .ToLowerInvariant()
                .Replace("_", " ")
                .Replace("-", " ")
                .Trim();
        }

        private string RemoveAccents(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return text;

            var normalizedString = text.Normalize(System.Text.NormalizationForm.FormD);
            var stringBuilder = new System.Text.StringBuilder();

            foreach (var c in normalizedString)
            {
                var unicodeCategory = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (unicodeCategory != System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    stringBuilder.Append(c);
                }
            }

            return stringBuilder.ToString().Normalize(System.Text.NormalizationForm.FormC);
        }
    }
}

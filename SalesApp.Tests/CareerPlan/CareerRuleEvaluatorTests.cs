using System;
using System.Collections.Generic;
using FluentAssertions;
using SalesApp.CareerPlan;
using SalesApp.Models;
using Xunit;

namespace SalesApp.Tests.CareerPlan
{
    public class CareerRuleEvaluatorTests
    {
        private readonly DateTime _refDate = new DateTime(2026, 10, 15, 0, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void Evaluate_ResolvesTargetSalesGoalAndChecksProgress()
        {
            var targetLevel = new ClassificationLevel
            {
                Id = 2,
                Name = "Beth",
                SalesGoal = 4_000_000m
            };

            var rule = new RuleNode(
                Type: RuleNodeType.Condition,
                Label: "Produção 12 meses ≥ Meta",
                Metric: MetricKind.Production,
                WindowMonths: 12,
                Op: ComparisonOp.GreaterThanOrEqual,
                Value: new RuleValue(Reference: "targetLevel.salesGoal")
            );

            // User has 2_000_000m production
            var contracts = new List<Contract>
            {
                new Contract
                {
                    SaleStartDate = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
                    TotalAmount = 2_000_000m,
                    HasPayment = true,
                    ContractStatus = new ContractStatusEntity { Name = "Active" }
                }
            };

            var inputs = new CareerMetricInputs(
                UserContracts: contracts,
                IsTeamOwner: false,
                ActiveTeamMembers: 0,
                DirectSubTeams: 0,
                ReferenceDate: _refDate
            );

            var result = CareerRuleEvaluator.Evaluate(rule, inputs, targetLevel);

            result.AllPassed.Should().BeFalse();
            result.Requirements.Should().HaveCount(1);
            var req = result.Requirements[0];
            req.Passed.Should().BeFalse();
            req.CurrentValue.Should().Be(2_000_000m);
            req.TargetValue.Should().Be(4_000_000m);
            req.Progress.Should().Be(0.5m);
            req.FormattedTarget.Should().Contain("4.000.000");
        }

        [Fact]
        public void Evaluate_WhenTargetRetentionDividedBy100()
        {
            var targetLevel = new ClassificationLevel
            {
                Id = 3,
                Name = "Guimel",
                Retention = 79 // 79% in database
            };

            var rule = new RuleNode(
                Type: RuleNodeType.Condition,
                Label: "Retenção ≥ Meta",
                Metric: MetricKind.StrictRetention,
                WindowMonths: 15,
                Op: ComparisonOp.GreaterThanOrEqual,
                Value: new RuleValue(Reference: "targetLevel.retention")
            );

            // User has 100% strict retention
            var contracts = new List<Contract>
            {
                new Contract
                {
                    SaleStartDate = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
                    TotalAmount = 100_000m,
                    HasPayment = true,
                    ContractStatus = new ContractStatusEntity { Name = "Active" }
                }
            };

            var inputs = new CareerMetricInputs(
                UserContracts: contracts,
                IsTeamOwner: false,
                ActiveTeamMembers: 0,
                DirectSubTeams: 0,
                ReferenceDate: _refDate
            );

            var result = CareerRuleEvaluator.Evaluate(rule, inputs, targetLevel);

            result.AllPassed.Should().BeTrue();
            result.Requirements[0].TargetValue.Should().Be(0.79m);
            result.Requirements[0].Passed.Should().BeTrue();
            result.Requirements[0].Progress.Should().Be(1.0m);
        }

        [Fact]
        public void Evaluate_WhenTargetFieldIsNull_ShowsUnconfiguredAndFails()
        {
            var targetLevel = new ClassificationLevel
            {
                Id = 3,
                Name = "Guimel",
                Retention = null // Not configured!
            };

            var rule = new RuleNode(
                Type: RuleNodeType.Condition,
                Metric: MetricKind.StrictRetention,
                WindowMonths: 15,
                Op: ComparisonOp.GreaterThanOrEqual,
                Value: new RuleValue(Reference: "targetLevel.retention")
            );

            var inputs = new CareerMetricInputs(
                UserContracts: new List<Contract>(),
                IsTeamOwner: false,
                ActiveTeamMembers: 0,
                DirectSubTeams: 0,
                ReferenceDate: _refDate
            );

            var result = CareerRuleEvaluator.Evaluate(rule, inputs, targetLevel);

            result.AllPassed.Should().BeFalse();
            result.Requirements[0].Passed.Should().BeFalse();
            result.Requirements[0].TargetValue.Should().BeNull();
            result.Requirements[0].FormattedTarget.Should().Be("Meta não configurada");
        }

        [Theory]
        [InlineData(1_680_000, 320_000, 79, true)]   // 100% gross (2M), exact 84% 2-paid (1.68M), 79% retention -> PASS
        [InlineData(1_679_999, 320_001, 100, false)] // 100% gross (2M), < 84% 2-paid -> FAIL
        [InlineData(1_680_000, 319_999, 100, false)] // < 100% gross (1.999M), 84% 2-paid -> FAIL
        [InlineData(1_680_000, 320_000, 78, false)]  // 100% gross, 84% 2-paid, < 79% retention -> FAIL
        public void Evaluate_Alternative84PercentRule_EvaluatesBoundariesCorrectly(
            decimal activeOldAmount,
            decimal recentAmount,
            int retentionPct,
            bool expectedPassed)
        {
            var targetLevel = new ClassificationLevel
            {
                Id = 1,
                Name = "Alef",
                SalesGoal = 2_000_000m,
                Retention = retentionPct
            };

            // Build the exact same rule tree as career-plan.json for Alef
            var rule = new RuleNode(
                Type: RuleNodeType.All,
                Children: new[]
                {
                    new RuleNode(
                        Type: RuleNodeType.Any,
                        Children: new[]
                        {
                            new RuleNode(
                                Type: RuleNodeType.Condition,
                                Label: "Contratos comercializados (12 meses) ≥ Meta",
                                Metric: MetricKind.CommercializedContracts,
                                WindowMonths: 12,
                                Eligibility: new EligibilityFilter(MinAgeMonths: 2),
                                Op: ComparisonOp.GreaterThanOrEqual,
                                Value: new RuleValue(Reference: "targetLevel.salesGoal")
                            ),
                            new RuleNode(
                                Type: RuleNodeType.All,
                                Children: new[]
                                {
                                    new RuleNode(
                                        Type: RuleNodeType.Condition,
                                        Label: "Produção Anual (12 meses) ≥ Meta",
                                        Metric: MetricKind.Production,
                                        WindowMonths: 12,
                                        Op: ComparisonOp.GreaterThanOrEqual,
                                        Value: new RuleValue(Reference: "targetLevel.salesGoal")
                                    ),
                                    new RuleNode(
                                        Type: RuleNodeType.Condition,
                                        Label: "Retenção 2 meses (12 meses) ≥ 84% da Meta",
                                        Metric: MetricKind.CommercializedContracts,
                                        WindowMonths: 12,
                                        Eligibility: new EligibilityFilter(MinAgeMonths: 2),
                                        Op: ComparisonOp.GreaterThanOrEqual,
                                        Value: new RuleValue(Reference: "targetLevel.salesGoal", Multiplier: 0.84m)
                                    )
                                }
                            )
                        }
                    ),
                    new RuleNode(
                        Type: RuleNodeType.Condition,
                        Label: "Retenção Estrita (15 meses)",
                        Metric: MetricKind.StrictRetention,
                        WindowMonths: 15,
                        Op: ComparisonOp.GreaterThanOrEqual,
                        Value: new RuleValue(Reference: "targetLevel.retention")
                    )
                }
            );

            // Force retentionPct using retention=79 vs 100% active contracts:
            // When retentionPct == 79, target is 79% and our active contracts give 100% retention -> passes.
            // To test retention < 79% in the 4th case, set targetLevel.Retention = 79 and add a defaulted contract?
            // Simpler: when retentionPct == 78, set targetLevel.Retention = 79 and make 1 contract Defaulted?
            // Actually, let's keep targetLevel.Retention = 79 and adjust contracts!
            targetLevel.Retention = 79;

            var contracts = new List<Contract>
            {
                new Contract
                {
                    IsActive = true,
                    SaleStartDate = _refDate.AddMonths(-4),
                    TotalAmount = activeOldAmount,
                    HasPayment = true,
                    ContractStatus = new ContractStatusEntity { Name = retentionPct < 79 ? "Defaulted" : "Active" }
                }
            };

            if (recentAmount > 0)
            {
                contracts.Add(new Contract
                {
                    IsActive = true,
                    // Same month as _refDate -> included in Production 12m, but paidMonths=1 (<2) so excluded from CommercializedContracts(minAge=2)
                    SaleStartDate = _refDate.AddDays(-5),
                    TotalAmount = recentAmount,
                    HasPayment = true,
                    ContractStatus = new ContractStatusEntity { Name = "Active" }
                });
            }

            var inputs = new CareerMetricInputs(
                UserContracts: contracts,
                IsTeamOwner: false,
                ActiveTeamMembers: 0,
                DirectSubTeams: 0,
                ReferenceDate: _refDate
            );

            var result = CareerRuleEvaluator.Evaluate(rule, inputs, targetLevel);

            result.AllPassed.Should().Be(expectedPassed);
            result.Requirements.Should().HaveCount(4);
            result.Requirements[0].IsAlternative.Should().BeFalse();
            result.Requirements[1].IsAlternative.Should().BeTrue();
            result.Requirements[2].IsAlternative.Should().BeTrue();
            result.Requirements[3].IsAlternative.Should().BeFalse();
        }
    }
}

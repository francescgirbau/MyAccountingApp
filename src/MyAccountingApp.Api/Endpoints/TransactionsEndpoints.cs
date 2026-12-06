using Microsoft.AspNetCore.Builder;
using MyAccountingApp.Application.DTOs;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Api.Endpoints;

public static class TransactionsEndpoints
{
    public static void MapTransactionsEndpoints(this WebApplication app)
    {
        const string prefix = ApiEndpoints.ApiPrefix;

        app.MapGet($"{prefix}/transactions", (ITransactionRepository repo, ILoanMovementRepository loanRepo, IAccountService accounts, string? categories = null) =>
        {
            List<Transaction> loanTransactions = loanRepo.GetAll().Select(m => m.Transaction).ToList();
            HashSet<Guid> loanTransactionIds = loanTransactions.Select(t => t.Id).ToHashSet();
            IEnumerable<Transaction> transactions = repo.GetAll().Concat(loanTransactions);

            if (!string.IsNullOrWhiteSpace(categories))
            {
                IReadOnlySet<string> parsed = categories
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                transactions = TransactionCategoryFilter.FilterByCategories(transactions, parsed, t => t.Category.ToString());
            }

            AccountAssignment assignment = accounts.GetAssignment();
            List<TransactionDto> result = transactions
                .Select(t => loanTransactionIds.Contains(t.Id)
                    ? t.ToDto() with { Source = "Loan", AccountName = assignment.Find("Loan")?.Name }
                    : t.ToDto() with { AccountName = assignment.Find(t.Source)?.Name })
                .ToList();
            return Results.Ok(result);
        });

        app.MapPost($"{prefix}/transactions", (CreateTransactionRequest request, ITransactionRepository repo, ITransactionValidator validator) =>
        {
            if (!Enum.TryParse<TransactionCategory>(request.Category, ignoreCase: true, out TransactionCategory category))
            {
                return Results.BadRequest(new { message = $"Invalid category: {request.Category}" });
            }

            if (category == TransactionCategory.FX_CONVERSION)
            {
                return Results.BadRequest(new { message = "FX_CONVERSION requires a pair; use POST /api/transactions/fx instead." });
            }

            Money money = new(request.Amount, request.Currency);
            Transaction transaction = new(request.Date, request.Description, money, category);

            ValidationResult validation = validator.Validate(transaction);
            if (!validation.IsValid)
            {
                return Results.BadRequest(validation.Errors);
            }

            repo.AddOrUpdate(transaction);
            return Results.Created($"/api/transactions/{transaction.Id}", transaction.ToDto());
        });

        app.MapPost($"{prefix}/transactions/fx", (CreateFxTransactionRequest request, ITransactionRepository repo, ITransactionValidator validator) =>
        {
            if (request.FromAmount <= 0 || request.ToAmount <= 0)
            {
                return Results.BadRequest(new { message = "fromAmount and toAmount must be positive." });
            }

            if (string.Equals(request.FromCurrency, request.ToCurrency, StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { message = "fromCurrency and toCurrency must differ." });
            }

            if (request.Rate is <= 0)
            {
                return Results.BadRequest(new { message = "rate must be positive when provided." });
            }

            Guid pairId = Guid.NewGuid();
            string description = string.IsNullOrWhiteSpace(request.Description)
                ? $"FX {request.FromCurrency}->{request.ToCurrency}"
                : request.Description;

            Transaction outLeg = new(request.Date, description, new Money(request.FromAmount, request.FromCurrency), TransactionCategory.FX_CONVERSION);
            outLeg.SetFxPair(pairId, FxLeg.Out, request.Rate);
            Transaction inLeg = new(request.Date, description, new Money(request.ToAmount, request.ToCurrency), TransactionCategory.FX_CONVERSION);
            inLeg.SetFxPair(pairId, FxLeg.In, request.Rate);

            if (request.Rate is not null)
            {
                decimal implied = request.ToAmount / request.FromAmount;
                if (!MatchesRate(implied, request.Rate.Value) && !MatchesRate(1 / implied, request.Rate.Value))
                {
                    return Results.BadRequest(new { message = $"rate {request.Rate:G} does not match amounts (implied {implied:G}) within tolerance." });
                }
            }

            ValidationResult outValidation = validator.Validate(outLeg);
            ValidationResult inValidation = validator.Validate(inLeg);
            if (!outValidation.IsValid || !inValidation.IsValid)
            {
                return Results.BadRequest(new { outErrors = outValidation.Errors, inErrors = inValidation.Errors });
            }

            repo.AddOrUpdate(outLeg);
            repo.AddOrUpdate(inLeg);
            return Results.Created(
                $"/api/transactions?ids={outLeg.Id},{inLeg.Id}",
                new FxCreateResponse(pairId, outLeg.ToDto(), inLeg.ToDto()));
        });

        app.MapPatch($"{prefix}/transactions/batch", (BatchTransactionPatchRequest request, ITransactionCommandService service) =>
        {
            if (request.Ids is null || request.Ids.Count == 0)
            {
                return Results.BadRequest(new { message = "ids are required." });
            }

            if (request.Patch is null || request.Patch.Category is null)
            {
                return Results.BadRequest(new { message = "patch.category is required." });
            }

            BatchPatchResult result = service.PatchMany(request.Ids, request.Patch);
            return Results.Ok(result);
        });

        app.MapPost($"{prefix}/transactions/bulk-delete", (BulkDeleteRequest request, ITransactionCommandService service) =>
        {
            if (request.Ids is null || request.Ids.Count == 0)
            {
                return Results.BadRequest(new { message = "ids are required." });
            }

            BatchDeleteResult result = service.DeleteMany(request.Ids);
            return Results.Ok(result);
        });

        app.MapPut($"{prefix}/transactions/{{id:guid}}", (Guid id, CreateTransactionRequest request, ITransactionRepository repo, ITransactionValidator validator) =>
        {
            IResult response = Results.NotFound(new { id, message = "Transaction not found" });

            // Looking the row up and replacing it are one operation: a row deleted meanwhile stays deleted.
            repo.Modify(rows =>
            {
                int index = rows.FindIndex(t => t.Id == id);
                if (index < 0)
                {
                    return false;
                }

                Transaction existing = rows[index];

                if (!Enum.TryParse<TransactionCategory>(request.Category, ignoreCase: true, out TransactionCategory category))
                {
                    response = Results.BadRequest(new { message = $"Invalid category: {request.Category}" });
                    return false;
                }

                Money money = new(request.Amount, request.Currency);
                Transaction transaction = existing.CopyEdited(request.Date, request.Description, money, category);

                ValidationResult validation = validator.Validate(transaction);
                if (!validation.IsValid)
                {
                    response = Results.BadRequest(validation.Errors);
                    return false;
                }

                rows.RemoveAt(index);
                rows.Add(transaction);
                response = Results.Ok(transaction.ToDto());
                return true;
            });

            return response;
        });

        app.MapDelete($"{prefix}/transactions/{{id:guid}}", (Guid id, ITransactionRepository repo) =>
        {
            Transaction? existing = repo.GetAll().FirstOrDefault(t => t.Id == id);
            if (existing is null)
            {
                return Results.NotFound(new { id, message = "Transaction not found" });
            }

            repo.Delete(existing);
            return Results.NoContent();
        });

        app.MapDelete($"{prefix}/transactions/year/{{year:int}}", (int year, ITransactionRepository repo, IPortfolioRepository portfolioRepo, IOptionTransactionRepository optionRepo) =>
        {
            // Read the other two before deleting anything: an unreadable file must stop the whole deletion.
            _ = portfolioRepo.GetAllTransactions();
            _ = optionRepo.GetAll();

            int transactionsRemoved = repo.DeleteByYear(year);
            int assetsRemoved = portfolioRepo.DeleteByYear(year);
            int optionsRemoved = optionRepo.DeleteByYear(year);
            return Results.Ok(new DeleteYearResultDto(year, transactionsRemoved, assetsRemoved, optionsRemoved));
        });

        app.MapGet($"{prefix}/transactions/year/{{year:int}}/count", (int year, ITransactionRepository repo, IPortfolioRepository portfolioRepo, IOptionTransactionRepository optionRepo) =>
        {
            int transactions = repo.GetAll().Count(t => t.Date.Year == year);
            int assets = portfolioRepo.GetAllTransactions().Count(a => a.Transaction.Date.Year == year);
            int options = optionRepo.GetAll().Count(o => o.Transaction.Date.Year == year);
            return Results.Ok(new DeleteYearCountDto(year, transactions, assets, options));
        });

        app.MapGet($"{prefix}/asset-transactions", (IPortfolioRepository repo) =>
        {
            List<AssetTransactionDto> transactions = repo.GetAllTransactions().Select(t => t.ToDto()).ToList();
            return Results.Ok(transactions);
        });

        app.MapGet($"{prefix}/asset-transactions/{{symbol}}", (string symbol, IPortfolioRepository repo) =>
        {
            List<AssetTransactionDto> transactions = repo.GetAssetTransactions(symbol).Select(t => t.ToDto()).ToList();
            return Results.Ok(transactions);
        });

        app.MapPost($"{prefix}/asset-transactions", (CreateAssetTransactionRequest request, IPortfolioRepository repo, ITransactionValidator validator) =>
        {
            if (!Enum.TryParse<TransactionCategory>(request.Category, ignoreCase: true, out TransactionCategory category))
            {
                return Results.BadRequest(new { message = $"Invalid category: {request.Category}" });
            }

            if (!Enum.TryParse<AssetTransactionType>(request.Type, ignoreCase: true, out AssetTransactionType type))
            {
                return Results.BadRequest(new { message = $"Invalid type: {request.Type}" });
            }

            Money money = new(request.Amount, request.Currency);
            Transaction transaction = new(request.Date, request.Description, money, category);

            ValidationResult validation = validator.Validate(transaction);
            if (!validation.IsValid)
            {
                return Results.BadRequest(validation.Errors);
            }

            AssetTransaction assetTx = new(transaction, request.Symbol, request.Quantity, type);
            repo.AddOrUpdate(assetTx);
            return Results.Created($"/api/asset-transactions/{transaction.Id}", assetTx.ToDto());
        });

        app.MapPut($"{prefix}/asset-transactions/{{id:guid}}", (Guid id, CreateAssetTransactionRequest request, IPortfolioRepository repo, ITransactionValidator validator) =>
        {
            IResult response = Results.NotFound(new { id, message = "Asset transaction not found" });

            // Looking the row up and replacing it are one operation: a row deleted meanwhile stays deleted.
            repo.Modify(rows =>
            {
                int index = rows.FindIndex(t => t.Transaction.Id == id);
                if (index < 0)
                {
                    return false;
                }

                AssetTransaction existing = rows[index];

                if (!Enum.TryParse<TransactionCategory>(request.Category, ignoreCase: true, out TransactionCategory category))
                {
                    response = Results.BadRequest(new { message = $"Invalid category: {request.Category}" });
                    return false;
                }

                if (!Enum.TryParse<AssetTransactionType>(request.Type, ignoreCase: true, out AssetTransactionType type))
                {
                    response = Results.BadRequest(new { message = $"Invalid type: {request.Type}" });
                    return false;
                }

                Money money = new(request.Amount, request.Currency);
                Transaction transaction = existing.Transaction.CopyEdited(request.Date, request.Description, money, category);

                ValidationResult validation = validator.Validate(transaction);
                if (!validation.IsValid)
                {
                    response = Results.BadRequest(validation.Errors);
                    return false;
                }

                AssetTransaction assetTx = existing.CopyEdited(transaction, request.Symbol, request.Quantity, type);
                rows.RemoveAt(index);
                rows.Add(assetTx);
                response = Results.Ok(assetTx.ToDto());
                return true;
            });

            return response;
        });

        app.MapPatch($"{prefix}/asset-transactions/batch", (BatchAssetTransactionPatchRequest request, IAssetTransactionCommandService service) =>
        {
            if (request.Ids is null || request.Ids.Count == 0)
            {
                return Results.BadRequest(new { message = "ids are required." });
            }

            if (request.Patch is null || request.Patch.Symbol is null)
            {
                return Results.BadRequest(new { message = "patch.symbol is required." });
            }

            BatchPatchResult result = service.PatchMany(request.Ids, request.Patch);
            return Results.Ok(result);
        });

        app.MapPost($"{prefix}/asset-transactions/split/preview", (SplitAdjustmentRequest request, IAssetTransactionCommandService service) =>
        {
            if (string.IsNullOrWhiteSpace(request.Symbol))
            {
                return Results.BadRequest(new { message = "symbol is required." });
            }

            if (request.Factor <= 0)
            {
                return Results.BadRequest(new { message = "factor must be greater than zero." });
            }

            SplitAdjustmentPreview preview = service.PreviewSplit(request.Symbol, request.Factor, request.AsOfDate);
            return Results.Ok(preview);
        });

        app.MapPost($"{prefix}/asset-transactions/split", (SplitAdjustmentRequest request, IAssetTransactionCommandService service) =>
        {
            if (string.IsNullOrWhiteSpace(request.Symbol))
            {
                return Results.BadRequest(new { message = "symbol is required." });
            }

            if (request.Factor <= 0)
            {
                return Results.BadRequest(new { message = "factor must be greater than zero." });
            }

            SplitAdjustmentResult result = service.ApplySplit(request.Symbol, request.Factor, request.AsOfDate);
            return Results.Ok(result);
        });

        app.MapPost($"{prefix}/asset-transactions/bulk-delete", (BulkDeleteRequest request, IAssetTransactionCommandService service) =>
        {
            if (request.Ids is null || request.Ids.Count == 0)
            {
                return Results.BadRequest(new { message = "ids are required." });
            }

            BatchDeleteResult result = service.DeleteMany(request.Ids);
            return Results.Ok(result);
        });

        app.MapDelete($"{prefix}/asset-transactions/{{id:guid}}", (Guid id, IPortfolioRepository repo) =>
        {
            AssetTransaction? existing = repo.GetAllTransactions().FirstOrDefault(t => t.Transaction.Id == id);
            if (existing is null)
            {
                return Results.NotFound(new { id, message = "Asset transaction not found" });
            }

            repo.Delete(id);
            return Results.NoContent();
        });

        app.MapDelete($"{prefix}/asset-transactions/year/{{year:int}}", (int year, IPortfolioRepository portfolioRepo) =>
        {
            int removed = portfolioRepo.DeleteByYear(year);
            return Results.Ok(new DeleteAssetYearResultDto(year, removed));
        });

        app.MapGet($"{prefix}/asset-transactions/year/{{year:int}}/count", (int year, IPortfolioRepository portfolioRepo) =>
        {
            int assets = portfolioRepo.GetAllTransactions().Count(a => a.Transaction.Date.Year == year);
            return Results.Ok(new DeleteAssetYearCountDto(year, assets));
        });

        app.MapGet($"{prefix}/option-transactions", (IOptionTransactionRepository repo) =>
        {
            List<OptionTransactionDto> transactions = repo.GetAll().Select(t => t.ToDto()).ToList();
            return Results.Ok(transactions);
        });

        app.MapGet($"{prefix}/option-positions", (IOptionPositionService service) =>
        {
            IReadOnlyList<OptionPositionDto> positions = service.GetPositions();
            return Results.Ok(positions);
        });

        app.MapGet($"{prefix}/option-transactions/{{symbol}}", (string symbol, IOptionTransactionRepository repo) =>
        {
            List<OptionTransactionDto> transactions = repo.GetAll().Where(t => t.Symbol == symbol).Select(t => t.ToDto()).ToList();
            return Results.Ok(transactions);
        });

        app.MapPost($"{prefix}/option-transactions", (UpdateOptionTransactionRequest request, IOptionTransactionRepository repo) =>
        {
            if (!Enum.TryParse<TransactionCategory>(request.Category, ignoreCase: true, out TransactionCategory category))
            {
                return Results.BadRequest(new { message = $"Invalid category: {request.Category}" });
            }

            if (!Enum.TryParse<AssetTransactionType>(request.Type, ignoreCase: true, out AssetTransactionType type))
            {
                return Results.BadRequest(new { message = $"Invalid type: {request.Type}" });
            }

            Money money = new(request.Amount, request.Currency);
            Transaction transaction = new(request.Date, request.Description, money, category);
            OptionTransaction created = new(transaction, request.Symbol, request.Isin, request.Quantity, type);
            repo.Add(created);
            return Results.Created($"/api/option-transactions/{created.Transaction.Id}", created.ToDto());
        });

        app.MapPatch($"{prefix}/option-transactions/batch", (BatchOptionTransactionPatchRequest request, IOptionTransactionCommandService service) =>
        {
            if (request.Ids is null || request.Ids.Count == 0)
            {
                return Results.BadRequest(new { message = "ids are required." });
            }

            if (request.Patch is null || request.Patch.Symbol is null)
            {
                return Results.BadRequest(new { message = "patch.symbol is required." });
            }

            BatchPatchResult result = service.PatchMany(request.Ids, request.Patch);
            return Results.Ok(result);
        });

        app.MapPut($"{prefix}/option-transactions/{{id:guid}}", (Guid id, UpdateOptionTransactionRequest request, IOptionTransactionRepository repo) =>
        {
            OptionTransaction? existing = repo.GetAll().FirstOrDefault(t => t.Transaction.Id == id);
            if (existing is null)
            {
                return Results.NotFound(new { id, message = "Option transaction not found" });
            }

            if (!Enum.TryParse<TransactionCategory>(request.Category, ignoreCase: true, out TransactionCategory category))
            {
                return Results.BadRequest(new { message = $"Invalid category: {request.Category}" });
            }

            if (!Enum.TryParse<AssetTransactionType>(request.Type, ignoreCase: true, out AssetTransactionType type))
            {
                return Results.BadRequest(new { message = $"Invalid type: {request.Type}" });
            }

            Money money = new(request.Amount, request.Currency);
            Transaction transaction = existing.Transaction.CopyEdited(request.Date, request.Description, money, category);
            OptionTransaction updated = existing.CopyEdited(transaction, request.Symbol, request.Isin, request.Quantity, type);
            repo.Update(updated);
            return Results.Ok(updated.ToDto());
        });

        app.MapDelete($"{prefix}/option-transactions/{{id:guid}}", (Guid id, IOptionTransactionRepository repo) =>
        {
            bool deleted = repo.Delete(id);
            return deleted ? Results.NoContent() : Results.NotFound(new { id, message = "Option transaction not found" });
        });

        app.MapDelete($"{prefix}/option-transactions/year/{{year:int}}", (int year, IOptionTransactionRepository repo) =>
        {
            int removed = repo.DeleteByYear(year);
            return Results.Ok(new { year, deletedOptions = removed });
        });

        app.MapGet($"{prefix}/option-transactions/year/{{year:int}}/count", (int year, IOptionTransactionRepository repo) =>
        {
            int count = repo.GetAll().Count(t => t.Transaction.Date.Year == year);
            return Results.Ok(new { year, options = count });
        });
    }

    private static bool MatchesRate(decimal implied, decimal rate) =>
        Math.Abs(implied - rate) / rate <= FxConversionPairing.RateTolerance;
}

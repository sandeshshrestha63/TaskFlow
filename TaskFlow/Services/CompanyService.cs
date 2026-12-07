using Microsoft.EntityFrameworkCore;
using System.Threading.Tasks;
using TaskFlow.Data;
using TaskFlow.Exceptions;
using TaskFlow.Interfaces;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    public class CompanyService : ICompanyService
    {
        private readonly AppDbContext _context;

        public CompanyService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<Company> AddCompanyAsyc(Company company)
        {
            if (string.IsNullOrWhiteSpace(company.Name))
                throw new ValidationException("Company name is required.");

            bool exists = await _context.Companies
                .AnyAsync(x => x.Name == company.Name);

            if (exists)
                throw new ValidationException("A company with this name already exists.");

            await _context.Companies.AddAsync(company);
            await _context.SaveChangesAsync();
            return company;
        }

        public async Task<List<Company>> GetAllCompaniesAsync()
        {
            return await _context.Companies.ToListAsync();
        }

        public async Task<Company?> GetCompanyByIdAsync(int id)
        {
            return await _context.Companies.FirstOrDefaultAsync(x => x.Id == id);
        }

        public async Task UpdateCompanyAsync(Company company)
        {
            var existing = await _context.Companies.FirstOrDefaultAsync(x => x.Id == company.Id);

            if (existing != null)
            {
                bool deactivated = existing.IsActive && !company.IsActive;
                existing.Name = company.Name;
                existing.Email = company.Email;
                existing.PhoneNumber = company.PhoneNumber;
                existing.Address = company.Address;
                existing.Subdomain = company.Subdomain;
                existing.PlanId = company.PlanId;
                existing.CustomMaxPeople = company.CustomMaxPeople;
                existing.CustomMaxProjects = company.CustomMaxProjects;
                existing.BillingCycle = company.BillingCycle;
                existing.IsActive = company.IsActive;

                await _context.SaveChangesAsync();
                if (deactivated)
                    await LogOutCompanyUsersAsync(existing.Id);
            }
        }

        // Soft delete: the company and its data stay, its users can no longer log in. Edit can reactivate it.
        public async Task DeactivateCompanyAsync(int id)
        {
            var company = await _context.Companies.FindAsync(id);
            if (company != null && company.IsActive)
            {
                company.IsActive = false;
                await _context.SaveChangesAsync();
                await LogOutCompanyUsersAsync(id);
            }
        }

        // A new security stamp invalidates existing login cookies at the next validation (1 minute).
        private Task LogOutCompanyUsersAsync(int companyId)
        {
            var stamp = Guid.NewGuid().ToString();
            return _context.Users.Where(u => u.CompanyId == companyId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, stamp));
        }
    }
}

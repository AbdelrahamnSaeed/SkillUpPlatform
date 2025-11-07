using AutoMapper;
using MediatR;
using SkillUpPlatform.Application.Common.Models;
using SkillUpPlatform.Application.Features.Dashboard.Queries;
using SkillUpPlatform.Application.Features.Progress.Queries;
using SkillUpPlatform.Domain.Entities;
using SkillUpPlatform.Domain.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace SkillUpPlatform.Application.Features.Dashboard.Handlers
{
    public class GetDashboardOverviewQueryHandler : IRequestHandler<GetDashboardOverviewQuery, Result<DashboardOverviewDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public GetDashboardOverviewQueryHandler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<Result<DashboardOverviewDto>> Handle(GetDashboardOverviewQuery request, CancellationToken cancellationToken)
        {
            // Check if user exists
            var user = await _unitOfWork.Users.GetByIdAsync(request.UserId);
            if (user == null)
            {
                return Result<DashboardOverviewDto>.Failure("User not found");
            }

            // Initialize DTO
            var dashboardOverview = new DashboardOverviewDto();

            // Get all user learning paths
            var userLearningPaths = await _unitOfWork.UserLearningPaths.GetByUserIdAsync(request.UserId);
            var userLearningPathIds = userLearningPaths.Select(ulp => ulp.LearningPathId).ToList();

            // Calculate TotalLearningPaths
            dashboardOverview.TotalLearningPaths = userLearningPaths.Count();

            // Calculate Completed and InProgress Learning Paths
            int completedPaths = 0;
            double totalProgress = 0;
            foreach (var userLearningPath in userLearningPaths)
            {
                var progress = await _unitOfWork.UserProgress.GetLearningPathProgressPercentageAsync(
                    request.UserId,
                    userLearningPath.LearningPathId
                );
                if (progress >= 100)
                    completedPaths++;
                totalProgress += progress;
            }
            dashboardOverview.CompletedLearningPaths = completedPaths;
            dashboardOverview.InProgressLearningPaths = dashboardOverview.TotalLearningPaths - completedPaths;
            dashboardOverview.OverallProgress = userLearningPaths.Any()
                ? totalProgress / userLearningPaths.Count()
                : 0;

            // Calculate Assessments
            var assessments = new List<Assessment>();
            foreach (var learningPathId in userLearningPathIds)
            {
                var pathAssessments = await _unitOfWork.Assessments.GetAssessmentsByLearningPathAsync(learningPathId);
                assessments.AddRange(pathAssessments);
            }
            dashboardOverview.TotalAssessments = assessments.Count;

            // Calculate Completed Assessments
            var assessmentResults = await _unitOfWork.AssessmentResults.GetByUserIdAsync(request.UserId);
            dashboardOverview.CompletedAssessments = assessmentResults.Count();

            // Calculate Total Time Spent
            var userProgress = await _unitOfWork.UserProgress.FindAsync(up => up.UserId == request.UserId);
            dashboardOverview.TotalTimeSpentMinutes = userProgress.Sum(up => up.TimeSpentMinutes);

            // Calculate Unread Notifications
            dashboardOverview.UnreadNotifications = await _unitOfWork.NotificationRepository.GetUnreadCountAsync(request.UserId);

            // Calculate Achievements and Points
            var userAchievements = await _unitOfWork.AchievementRepository.GetUserAchievementsAsync(request.UserId);
            dashboardOverview.TotalAchievements = userAchievements.Count;
            dashboardOverview.TotalPoints = userAchievements.Sum(ua => ua.Achievement?.Points ?? 0);

            return Result<DashboardOverviewDto>.Success(dashboardOverview);
        }
    }

    public class GetLearningProgressQueryHandler : IRequestHandler<GetLearningProgressQuery, Result<DashboardLearningProgressDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public GetLearningProgressQueryHandler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<Result<DashboardLearningProgressDto>> Handle(GetLearningProgressQuery request, CancellationToken cancellationToken)
        {
            // Check if user exists
            var user = await _unitOfWork.Users.GetByIdAsync(request.UserId);
            if (user == null)
            {
                return Result<DashboardLearningProgressDto>.Failure("User not found");
            }

            // Initialize DTO
            var learningProgress = new DashboardLearningProgressDto();

            // Get all user learning paths
            var userLearningPaths = await _unitOfWork.UserLearningPaths.GetByUserIdAsync(request.UserId);
            var userLearningPathIds = userLearningPaths.Select(ulp => ulp.LearningPathId).ToList();

            // Calculate TotalLearningPaths
            learningProgress.TotalLearningPaths = userLearningPaths.Count();

            // Calculate Completed, InProgress, and LearningPathProgress
            int completedPaths = 0;
            double totalProgress = 0;
            var learningPathProgressList = new List<DashboardLearningPathProgressDto>();

            foreach (var userLearningPath in userLearningPaths)
            {
                // Get learning path details
                var learningPath = await _unitOfWork.LearningPaths.GetByIdAsync(userLearningPath.LearningPathId);
                if (learningPath == null)
                    continue;

                // Calculate progress for the learning path
                var progress = await _unitOfWork.UserProgress.GetLearningPathProgressPercentageAsync(
                    request.UserId,
                    userLearningPath.LearningPathId
                );

                // Calculate time spent
                var userProgress = await _unitOfWork.UserProgress.FindAsync(
                    up => up.UserId == request.UserId && up.Content.LearningPathId == userLearningPath.LearningPathId
                );
                var totalTimeSpentMinutes = userProgress.Sum(up => up.TimeSpentMinutes);
                var timeSpent = TimeSpan.FromMinutes(totalTimeSpentMinutes);

                // Update counts
                if (progress >= 100)
                    completedPaths++;
                totalProgress += progress;

                // Add to LearningPathProgress list
                learningPathProgressList.Add(new DashboardLearningPathProgressDto
                {
                    LearningPathId = userLearningPath.LearningPathId,
                    Title = learningPath.Title ?? string.Empty,
                    Progress = progress,
                    TimeSpent = timeSpent
                });
            }

            // Set DTO properties
            learningProgress.CompletedLearningPaths = completedPaths;
            learningProgress.InProgressLearningPaths = learningProgress.TotalLearningPaths - completedPaths;
            learningProgress.OverallProgress = userLearningPaths.Any()
                ? totalProgress / userLearningPaths.Count()
                : 0;
            learningProgress.LearningPathProgress = learningPathProgressList;

            return Result<DashboardLearningProgressDto>.Success(learningProgress);
        }
    }

    public class GetAchievementsQueryHandler : IRequestHandler<GetAchievementsQuery, Result<List<DashboardAchievementDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public GetAchievementsQueryHandler(IUnitOfWork unitOfWork, IMapper mapper)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        public async Task<Result<List<DashboardAchievementDto>>> Handle(GetAchievementsQuery request, CancellationToken cancellationToken)
        {
            // Get the current user's ID
            if (request.UserId == 0)
            {
                return Result<List<DashboardAchievementDto>>.Failure("Unauthorized access.");
            }

            // Fetch user achievements with their related Achievement data
            var userAchievements = await _unitOfWork.AchievementRepository
                .GetAllAsync();

            if (userAchievements == null || !userAchievements.Any())
            {
                return Result<List<DashboardAchievementDto>>.Success(new List<DashboardAchievementDto>());
            }

            // Map UserAchievement to DashboardAchievementDto
            var achievementDtos = _mapper.Map<List<DashboardAchievementDto>>(userAchievements);

            return Result<List<DashboardAchievementDto>>.Success(achievementDtos);
        }
    }

    public class GetPersonalizedRecommendationsQueryHandler : IRequestHandler<GetPersonalizedRecommendationsQuery, Result<List<PersonalizedRecommendationDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public GetPersonalizedRecommendationsQueryHandler(IUnitOfWork unitOfWork, IMapper mapper)
        {
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
        }

        public async Task<Result<List<PersonalizedRecommendationDto>>> Handle(GetPersonalizedRecommendationsQuery request, CancellationToken cancellationToken)
        {
            if (request.UserId == 0)
            {
                return Result<List<PersonalizedRecommendationDto>>.Failure("Unauthorized access.");
            }

            var userProgress = _unitOfWork.UserProgress.GetUserProgressByContentAsync(up => up.UserId == request.UserId, includeProperties: "Content");
            var userAchievements = _unitOfWork.AchievementRepository.GetUserAchievements(ua => ua.UserId == request.UserId, includeProperties: "Achievement");

            var learningPaths = await _unitOfWork.LearningPaths.GetAllAsync();
            var contents = await _unitOfWork.Contents.GetAllAsync();

            var completedCategories = userProgress
                .Where(up => up.IsCompleted)
                .Select(up => up.Content != null ? up.Content.ContentType.ToString() : string.Empty) // Manual null check                .Where(c => !string.IsNullOrEmpty(c))
                .Distinct()
                .ToList();

            var preferredCategories = completedCategories.Any()
                ? completedCategories
                : (await _unitOfWork.LearningPaths.GetAllAsync())
                    .Select(lp => lp.Category) // Verify this property exists
                    .Distinct()
                    .Take(1)
                    .ToList();

            var recommendations = new List<PersonalizedRecommendationDto>();

            var completedContentIds = userProgress.Select(up => up.ContentId).ToHashSet();
            var eligibleLearningPaths = learningPaths
                .Where(lp => !completedContentIds.Contains(lp.Id) &&
                             (string.IsNullOrEmpty(request.Category) || lp.Category == request.Category) &&
                             preferredCategories.Contains(lp.Category))
                .ToList();

            foreach (var lp in eligibleLearningPaths)
            {
                var dto = _mapper.Map<PersonalizedRecommendationDto>(lp);
                dto.Type = "LearningPath";
                dto.RecommendationScore = CalculateRecommendationScoreFromDb(userProgress.ToList(), lp.Category);
                dto.Reason = GenerateRecommendationReasonFromDb(userProgress.ToList(), lp.Category);
                recommendations.Add(dto);
            }

            var eligibleContents = contents
                .Where(c => !completedContentIds.Contains(c.Id) &&
                            (string.IsNullOrEmpty(request.Category) || c.ContentType.ToString() == request.Category) &&
                            preferredCategories.Contains(c.ContentType.ToString()))
                .ToList();

            foreach (var c in eligibleContents)
            {
                var dto = _mapper.Map<PersonalizedRecommendationDto>(c);
                dto.Type = c.ContentType.ToString();
                dto.RecommendationScore = CalculateRecommendationScoreFromDb(userProgress.ToList(), c.ContentType.ToString());
                dto.Reason = GenerateRecommendationReasonFromDb(userProgress.ToList(), c.ContentType.ToString());
                recommendations.Add(dto);
            }

            var finalRecommendations = recommendations
                .OrderByDescending(r => r.RecommendationScore)
                .Take(request.Limit)
                .ToList();

            return Result<List<PersonalizedRecommendationDto>>.Success(finalRecommendations);
        }

        private double CalculateRecommendationScoreFromDb(List<UserProgress> userProgress, string category)
        {
            var categoryCount = userProgress
                .Where(up => up.IsCompleted && up.Content?.ContentType.ToString() == category)
                .Count();
            return categoryCount > 0 ? Math.Min(0.9, 0.5 + (categoryCount * 0.1)) : 0.6;
        }

        private string GenerateRecommendationReasonFromDb(List<UserProgress> userProgress, string category)
        {
            var categoryCount = userProgress
                .Where(up => up.IsCompleted && up.Content?.ContentType.ToString() == category)
                .Count();
            return categoryCount > 0
                ? $"Recommended because you’ve completed {categoryCount} items in {category}."
                : $"Recommended to explore {category} based on your profile.";
        }
    }

    public class GetLearningCalendarQueryHandler : IRequestHandler<GetLearningCalendarQuery, Result<LearningCalendarDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public GetLearningCalendarQueryHandler(IUnitOfWork unitOfWork, IMapper mapper)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        public async Task<Result<LearningCalendarDto>> Handle(GetLearningCalendarQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var targetDate = request.Month.HasValue && request.Year.HasValue
                    ? new DateTime(request.Year.Value, request.Month.Value, 1)
                    : DateTime.Now;

                var userLearningPaths = await _unitOfWork.UserLearningPaths.GetByUserIdAsync(request.UserId);
                var userProgress = await _unitOfWork.UserProgress.FindAsync(up => up.UserId == request.UserId);
                var assessments = await _unitOfWork.Assessments.FindAsync(a => a.IsActive);

                var calendar = new LearningCalendarDto
                {
                    Events = assessments
                        .Where(a => userLearningPaths.Any(ulp => ulp.LearningPathId == a.LearningPathId && ulp.Status != LearningPathStatus.Completed))
                        .Select(a =>
                        {
                            var eventDto = _mapper.Map<CalendarEventDto>(a);
                            var relatedUlp = userLearningPaths.FirstOrDefault(ulp => ulp.LearningPathId == a.LearningPathId);
                            eventDto.Date = relatedUlp != null ? relatedUlp.EnrolledAt.AddDays(30) : DateTime.Now;
                            return eventDto;
                        })
                        .Where(e => e.Date.Year == targetDate.Year && e.Date.Month == targetDate.Month)
                        .ToList(),
                    StudyStreaks = await CalculateStudyStreaks(request.UserId),
                    DailyProgress = userProgress
                        .Where(up => up.CompletedAt.HasValue && up.CompletedAt.Value.Year == targetDate.Year && up.CompletedAt.Value.Month == targetDate.Month)
                        .GroupBy(up => up.CompletedAt!.Value.Date)
                        .ToDictionary(
                            g => g.Key,
                            g => g.Count(up => up.IsCompleted))
                };

                return Result<LearningCalendarDto>.Success(calendar);
            }
            catch (Exception ex)
            {
                return Result<LearningCalendarDto>.Failure($"Failed to retrieve learning calendar: {ex.Message}");
            }
        }

        private async Task<List<StudyStreakDto>> CalculateStudyStreaks(int userId)
        {
            var activities = await _unitOfWork.UserActivityRepository.GetByUserIdAsync(userId);
            var streaks = new List<StudyStreakDto>();
            var orderedActivities = activities
                .Where(a => a.ActivityType == "ContentCompleted" || a.ActivityType == "AssessmentCompleted")
                .OrderByDescending(a => a.Timestamp)
                .ToList();

            if (!orderedActivities.Any())
            {
                return streaks;
            }

            var currentStreak = CalculateCurrentStreak(orderedActivities);
            streaks.Add(currentStreak);
            return streaks;
        }

        private StudyStreakDto CalculateCurrentStreak(IEnumerable<UserActivity> activities)
        {
            var orderedActivities = activities.ToList();
            if (!orderedActivities.Any())
            {
                return new StudyStreakDto
                {
                    StartDate = DateTime.Today,
                    EndDate = DateTime.Today,
                    Days = 0,
                    IsActive = false
                };
            }

            int streakDays = 1;
            var currentDate = orderedActivities.First().Timestamp.Date;
            var previousDate = currentDate;

            foreach (var activity in orderedActivities.Skip(1))
            {
                var activityDate = activity.Timestamp.Date;
                if ((previousDate - activityDate).Days == 1)
                {
                    streakDays++;
                    previousDate = activityDate;
                }
                else if ((previousDate - activityDate).Days > 1)
                {
                    break;
                }
            }

            return new StudyStreakDto
            {
                StartDate = previousDate,
                EndDate = currentDate,
                Days = streakDays,
                IsActive = currentDate == DateTime.Today
            };
        }
    }

    public class GetRecentActivitiesQueryHandler : IRequestHandler<GetRecentActivitiesQuery, Result<List<ActivityDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public GetRecentActivitiesQueryHandler(IUnitOfWork unitOfWork, IMapper mapper)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        public async Task<Result<List<ActivityDto>>> Handle(GetRecentActivitiesQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var activities = await _unitOfWork.UserActivityRepository.GetRecentActivityAsync(request.UserId, request.Limit);
                var result = _mapper.Map<List<ActivityDto>>(activities);

                return Result<List<ActivityDto>>.Success(result);
            }
            catch (Exception ex)
            {
                return Result<List<ActivityDto>>.Failure($"Failed to retrieve recent activities: {ex.Message}");
            }
        }
    }

    public class GetLearningStatisticsQueryHandler : IRequestHandler<GetLearningStatisticsQuery, Result<LearningStatisticsDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public GetLearningStatisticsQueryHandler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<Result<LearningStatisticsDto>> Handle(GetLearningStatisticsQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var startDate = request.Period.ToLower() switch
                {
                    "weekly" => DateTime.Now.AddDays(-7),
                    "yearly" => DateTime.Now.AddYears(-1),
                    _ => DateTime.Now.AddMonths(-1)
                };

                // جلب بيانات UserProgress باستخدام IUnitOfWork
                var userProgress = await _unitOfWork.UserProgress.FindAsync(up =>
                    up.UserId == request.UserId && up.CompletedAt >= startDate);

                // جلب الـ sessions النشطة
                var sessions = await _unitOfWork.UserSessions.GetActiveSessionsAsync(request.UserId);

                // معالجة البيانات
                var totalTime = userProgress.Sum(up => up.TimeSpentMinutes);
                var totalSessions = sessions.Count();

                var stats = new LearningStatisticsDto
                {
                    TotalTimeSpent = TimeSpan.FromMinutes(totalTime),
                    TotalSessions = totalSessions,
                    AverageSessionTime = totalSessions > 0 ? totalTime / totalSessions : 0,
                    CompletedContents = userProgress.Count(up => up.IsCompleted),
                    TotalContents = userProgress.Count(),
                    CompletionRate = userProgress.Any() ? (double)userProgress.Count(up => up.IsCompleted) / userProgress.Count() * 100 : 0,
                    DailyStats = userProgress
                        .Where(up => up.CompletedAt.HasValue)
                        .GroupBy(up => up.CompletedAt!.Value.Date)
                        .Select(g => new DailyStatisticDto
                        {
                            Date = g.Key,
                            TimeSpent = TimeSpan.FromMinutes(g.Sum(up => up.TimeSpentMinutes)),
                            CompletedContents = g.Count(up => up.IsCompleted),
                            Sessions = g.Count()
                        })
                        .ToList()
                };

                return Result<LearningStatisticsDto>.Success(stats);
            }
            catch (Exception ex)
            {
                return Result<LearningStatisticsDto>.Failure($"Failed to retrieve learning statistics: {ex.Message}");
            }
        }
    }
   /* public class GetStudyStreakQueryHandler : IRequestHandler<GetStudyStreakQuery, Result<StudyStreakDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public GetStudyStreakQueryHandler(IUnitOfWork unitOfWork, IMapper mapper)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        public async Task<Result<StudyStreakDto>> Handle(GetStudyStreakQuery request, CancellationToken cancellationToken)
        {
            try
            {
                // جلب الـ streak من جدول StudyStreaks باستخدام IStudyStreakRepository
                var streak = await _unitOfWork.StudyStreaks.GetByUserIdAsync(request.UserId);

                if (streak == null)
                {
                    // إرجاع قيم افتراضية لو مفيش streak
                    return Result<StudyStreakDto>.Success(new StudyStreakDto
                    {
                        StartDate = DateTime.Today,
                        EndDate = DateTime.Today,
                        Days = 0,
                        IsActive = false
                    });
                }

                // تحويل الكيان إلى DTO باستخدام AutoMapper
                var streakDto = _mapper.Map<StudyStreakDto>(streak);
                return Result<StudyStreakDto>.Success(streakDto);
            }
            catch (Exception ex)
            {
                return Result<StudyStreakDto>.Failure($"Failed to retrieve study streak: {ex.Message}");
            }
        }
    }*/
}

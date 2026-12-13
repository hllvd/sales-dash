import React, { useState, useEffect } from 'react';
import { MantineProvider } from '@mantine/core';
import { Notifications } from '@mantine/notifications';
import LoginPage from './components/LoginPage';
import UsersPage from './components/UsersPage';
import UserTreePage from './components/UserTreePage';
import ContractsPage from './components/ContractsPage';
import PVPage from './components/PVPage';
import MyContractsPage from './components/MyContractsPage';
import LateChecklistPage from './components/LateChecklistPage';
import MatriculasPage from './components/MatriculasPage';
import TeamsPage from './components/TeamsPage';
import TeamCalendarPage from './components/TeamCalendarPage';
import StoresPage from './components/StoresPage';
import GroupsPage from './components/GroupsPage';
import ClassificationsPage from './components/ClassificationsPage';
import CareerPlanPage from './components/CareerPlanPage';
import { CareerPlanConsultantsPage } from './components/CareerPlanConsultantsPage';
import MyCareerPlanPage from './components/MyCareerPlanPage';
import MyProfilePage from './components/MyProfilePage';
import PreferencesPage from './components/PreferencesPage';
import ImportHistoryPage from './components/ImportHistoryPage';
import ImportWizardPage from './components/ImportWizardPage';
import BatchImportPage from './components/BatchImportPage';
import AccessControlPage from './components/AccessControlPage';
import ScrapeDashboard from './components/Scrape/ScrapeDashboard';
import ScrapeRunDetailPage from './components/Scrape/ScrapeRunDetailPage';
import ReportsRouter from './components/Reports/ReportsRouter';
import ViewsRouter from './components/Reports/ViewsRouter';
import MatriculaHealthPage from './components/Monitoring/MatriculaHealthPage';
import MonitoringContractsPage from './components/Monitoring/MonitoringContractsPage';
import LicensingPage from './components/Monitoring/LicensingPage';
import UserMetadataAdminPage from './components/UserMetadataAdmin/UserMetadataAdminPage';
import AdminRegistrationPage from './components/AdminRegistrationPage';
import TesterPage from './components/TesterPage';
import BatchPage from './components/BatchPage';
import ContractReconciliationPage from './components/ContractReconciliationPage';
import RetentionFilterPage from './components/RetentionFilterPage';
import ContractMigrationTool from './components/AdminTools/ContractMigrationTool';
import SqsQueuePanel from './components/AdminTools/SqsQueuePanel';
import TeamInconsistenciesTool from './components/AdminTools/TeamInconsistenciesTool';
import DeletedContractsTool from './components/AdminTools/DeletedContractsTool';
import ContractComparisonTool from './components/AdminTools/ContractComparisonTool';
import FeatureFlagsTool from './components/AdminTools/FeatureFlagsTool';
import RequestsPage from './components/RequestsPage';
import DocumentPage from './components/Document/DocumentPage';
import DocumentIndex from './components/Document/DocumentIndex';
import SurveyPage from './components/Survey/SurveyPage';
import { MyQAPage } from './components/Survey/MyQAPage';
import { SurveyModal } from './components/Survey/SurveyModal';
import { StickyHelpButton } from './components/Document/StickyHelpButton';
import { surveyPollingService } from './services/surveyPollingService';
import { ContractsProvider } from './contexts/ContractsContext';
import { UsersProvider } from './contexts/UsersContext';
import { CurrentUserProvider } from './contexts/CurrentUserContext';
import { FeatureFlagsProvider, useFeatureFlags } from './contexts/FeatureFlagsContext';
import { FEATURE_FLAGS } from './constants/featureFlags';
import { BuildInfoProvider } from './contexts/BuildInfoContext';
import { ReferenceDataProvider } from './contexts/ReferenceDataContext';
import '@mantine/core/styles.css';
import '@mantine/notifications/styles.css';
import '@mantine/charts/styles.css';
import ErrorBoundary from './components/ErrorBoundary';
import './App.css';

const FeatureRouteGuard: React.FC<{ flagKey: string; children: React.ReactElement }> = ({ flagKey, children }) => {
  const { isFeatureEnabled, loading } = useFeatureFlags();

  useEffect(() => {
    if (!loading && !isFeatureEnabled(flagKey)) {
      window.location.hash = '#/home';
    }
  }, [flagKey, isFeatureEnabled, loading]);

  if (loading || !isFeatureEnabled(flagKey)) {
    return null;
  }

  return children;
};

function App() {
  const isAuthenticated = localStorage.getItem('token');
  const [currentRoute, setCurrentRoute] = useState(window.location.hash || '#/my-contracts');

  useEffect(() => {
    const checkRedirect = () => {
      const hash = window.location.hash || '#/my-contracts';
      if (hash.startsWith('#/document') || hash.startsWith('#/documents')) {
        const redirected = hash.replace(/^#\/documents?/, '#/help');
        window.location.replace(redirected);
        return true;
      }
      return false;
    };

    if (checkRedirect()) {
      return;
    }

    const handleHashChange = () => {
      if (checkRedirect()) {
        return;
      }
      setCurrentRoute(window.location.hash || '#/my-contracts');
    };

    window.addEventListener('hashchange', handleHashChange);
    return () => window.removeEventListener('hashchange', handleHashChange);
  }, []);

  useEffect(() => {
    if (typeof (window as any).gtag === 'function') {
      (window as any).gtag('event', 'page_view', {
        page_path: currentRoute,
        page_title: document.title,
      });
    }
  }, [currentRoute]);

  useEffect(() => {
    if (isAuthenticated) {
      surveyPollingService.start();
    }
    return () => {
      surveyPollingService.stop();
    };
  }, [isAuthenticated]);

  const routePath = currentRoute.split('?')[0];
  const isPublicRoute = routePath === '#/user/registration/admin';

  if (!isAuthenticated && !isPublicRoute) {
    return (
      <div className="App">
        <LoginPage />
      </div>
    );
  }

  const renderPage = () => {
    if (routePath.startsWith('#/reports')) {
      return <ReportsRouter currentRoute={currentRoute} />;
    }

    if (routePath.startsWith('#/views')) {
      return <ViewsRouter currentRoute={currentRoute} />;
    }

    if (routePath.startsWith('#/scrapes/runs/')) {
      const runId = routePath.replace('#/scrapes/runs/', '');
      return <ScrapeRunDetailPage runId={runId} />;
    }

    if (routePath.startsWith('#/document') || routePath.startsWith('#/documents')) {
      const redirected = currentRoute.replace(/^#\/documents?/, '#/help');
      window.location.replace(redirected);
      return null;
    }

    if (routePath.startsWith('#/help')) {
      const docPath = routePath.replace(/^#\/help\/?/, '');
      if (!docPath) {
        return <DocumentIndex />;
      }
      return <DocumentPage docPath={docPath} />;
    }

    switch (routePath) {
      case '#/user/registration/admin':
        return <AdminRegistrationPage />;
      case '#/users':
        return <UsersPage />;
      case '#/users/tree':
        return <UserTreePage />;
      case '#/contracts':
        return <ContractsPage />;
      case '#/point-of-sale':
        return <PVPage />;
      case '#/late-checklist':
        return (
          <FeatureRouteGuard flagKey={FEATURE_FLAGS.LATE_CHECKLIST}>
            <LateChecklistPage />
          </FeatureRouteGuard>
        );
      case '#/my-contracts':
        return <MyContractsPage />;
      case '#/matriculas':
        return <MatriculasPage />;
      case '#/teams':
        return <TeamsPage />;
      case '#/teams/calendar':
        return <TeamCalendarPage />;
      case '#/stores':
        return <StoresPage />;
      case '#/classifications':
        return <ClassificationsPage />;
      case '#/career-plan':
        return <CareerPlanPage />;
      case '#/career-plan/consultants':
        return <CareerPlanConsultantsPage />;
      case '#/my-career-plan':
        return <MyCareerPlanPage />;
      case '#/my-profile':
        return <MyProfilePage />;
      case '#/preferences':
        return <PreferencesPage />;
      case '#/import-history':
        return <ImportHistoryPage />;
      case '#/import-wizard':
        return (
          <FeatureRouteGuard flagKey={FEATURE_FLAGS.IMPORT_WIZARD}>
            <ImportWizardPage />
          </FeatureRouteGuard>
        );
      case '#/batch-import':
        return <BatchImportPage />;
      case '#/access-control':
        return <AccessControlPage />;
      case '#/scrapes':
      case '#/scrapes/historial':
        return <ScrapeDashboard initialTab={currentRoute === '#/scrapes/historial' ? 'history' : 'links'} />;
      case '#/monitoring/matricula-health':
        return <MatriculaHealthPage />;
      case '#/monitoring/contracts':
        return <MonitoringContractsPage />;
      case '#/monitoring/licensing':
        return <LicensingPage />;
      case '#/user-metadata-fields':
        return <UserMetadataAdminPage />;
      case '#/tester':
        return <TesterPage />;
      case '#/batch':
        return <BatchPage />;
      case '#/contract-reconciliation':
        return <ContractReconciliationPage />;
      case '#/retention-filter':
        return <RetentionFilterPage />;
      case '#/admin-tools/migrate-contracts':
        return <ContractMigrationTool />;
      case '#/admin-tools/sqs-queue':
        return <SqsQueuePanel />;
      case '#/admin-tools/team-inconsistencies':
        return <TeamInconsistenciesTool />;
      case '#/admin-tools/deleted-contracts':
        return <DeletedContractsTool />;
      case '#/admin-tools/compare-contracts':
        return <ContractComparisonTool />;
      case '#/admin-tools/feature-flags':
        return <FeatureFlagsTool />;
      case '#/requests':
        return <RequestsPage />;
      case '#/surveys':
        return <SurveyPage />;
      case '#/qa':
        return <MyQAPage />;
      case '#/groups':
      case '#/grupos':
        return <GroupsPage />;
      case '#/dashboards':
      case '#/home':
      default:
        return <MyContractsPage />;
    }
  };

  return (
    <BuildInfoProvider>
      <CurrentUserProvider>
        <FeatureFlagsProvider>
          <UsersProvider>
            <ContractsProvider>
              <ReferenceDataProvider>
                <MantineProvider>
                  <Notifications />
                  <SurveyModal />
                  <StickyHelpButton />
                  <ErrorBoundary>
                    {renderPage()}
                  </ErrorBoundary>
                </MantineProvider>
              </ReferenceDataProvider>
            </ContractsProvider>
          </UsersProvider>
        </FeatureFlagsProvider>
      </CurrentUserProvider>
    </BuildInfoProvider>
  );
}

export default App;
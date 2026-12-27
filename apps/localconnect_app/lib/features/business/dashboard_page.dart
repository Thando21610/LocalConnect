import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/widgets/common.dart';
import 'providers.dart';

class DashboardPage extends ConsumerWidget {
  const DashboardPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return PageBody(
      title: 'BizAssist',
      actions: [
        IconButton(tooltip: 'Refresh', onPressed: () => ref.invalidate(dashboardProvider), icon: const Icon(Icons.refresh)),
      ],
      children: [
        AsyncView(
          value: ref.watch(dashboardProvider),
          onRetry: () => ref.invalidate(dashboardProvider),
          data: (d) {
            final business = d.business;
            if (business == null) {
              return EmptyState(
                icon: Icons.storefront_outlined,
                title: 'Set up your business profile',
                message: 'Customers can find you once an administrator has verified it.',
                action: FilledButton(onPressed: () => context.go('/biz/profile'), child: const Text('Create business profile')),
              );
            }
            final notice = business.isArchived
                ? 'An administrator removed this listing. It is hidden and cannot be edited.'
                : switch (business.status) {
              'Pending' => 'Waiting for verification. Your listing is not public yet.',
              'Rejected' => 'Not approved: ${business.statusReason}. Edit your profile to resubmit.',
              'Suspended' => 'Suspended: ${business.statusReason}. Your listing is hidden.',
              _ => 'Your listing is public.',
            };
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                KiteCard(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(business.name, style: Theme.of(context).textTheme.titleLarge),
                      const SizedBox(height: 6),
                      StatusBadge(business.status),
                      const SizedBox(height: 6),
                      Text(notice),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    FilledButton.tonalIcon(
                      onPressed: () => context.go('/biz/profile'),
                      icon: const Icon(Icons.edit_outlined, size: 18),
                      label: const Text('Edit profile'),
                    ),
                    FilledButton.tonalIcon(
                      onPressed: () => context.go('/biz/catalogue'),
                      icon: const Icon(Icons.inventory_2_outlined, size: 18),
                      label: const Text('Products and services'),
                    ),
                    FilledButton.tonalIcon(
                      onPressed: () => context.go('/biz/billing'),
                      icon: const Icon(Icons.payments_outlined, size: 18),
                      label: const Text('Subscription'),
                    ),
                  ],
                ),
                const SizedBox(height: 16),
                KiteStatGrid(
                  height: 130,
                  minTileWidth: 160,
                  children: [
                    KiteStat(label: 'New enquiries', value: '${d.newEnquiries}'),
                    KiteStat(label: 'Open enquiries', value: '${d.openEnquiries}'),
                    KiteStat(label: 'Draft quotations', value: '${d.draftQuotes}'),
                    KiteStat(label: 'Awaiting customer', value: '${d.awaitingResponse}'),
                    KiteStat(label: 'Accepted quotations', value: '${d.acceptedQuotes}'),
                    KiteStat(label: 'Accepted value', value: money(d.acceptedValue)),
                    KiteStat(label: 'Listed items', value: '${d.activeItems}'),
                  ],
                ),
              ],
            );
          },
        ),
      ],
    );
  }
}

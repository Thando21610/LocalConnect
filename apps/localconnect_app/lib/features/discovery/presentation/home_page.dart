import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:kite_ui/kite_ui.dart';

import '../../../core/network/api_providers.dart';

class HomePage extends ConsumerStatefulWidget {
  const HomePage({super.key});

  @override
  ConsumerState<HomePage> createState() => _HomePageState();
}

class _HomePageState extends ConsumerState<HomePage> {
  int _selectedIndex = 0;
  final _searchController = TextEditingController();

  static const _destinations = [
    NavigationDestination(icon: Icon(Icons.explore_outlined), selectedIcon: Icon(Icons.explore), label: 'Discover'),
    NavigationDestination(icon: Icon(Icons.favorite_border), selectedIcon: Icon(Icons.favorite), label: 'Saved'),
    NavigationDestination(icon: Icon(Icons.chat_bubble_outline), selectedIcon: Icon(Icons.chat_bubble), label: 'Enquiries'),
    NavigationDestination(icon: Icon(Icons.storefront_outlined), selectedIcon: Icon(Icons.storefront), label: 'BizAssist'),
  ];

  @override
  void dispose() {
    _searchController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final width = MediaQuery.sizeOf(context).width;
    final isWide = width >= 900;
    final isMedium = width >= 600;
    final scheme = Theme.of(context).colorScheme;
    final apiStatus = ref.watch(apiHealthProvider);

    return Scaffold(
      appBar: AppBar(
        title: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(Icons.location_city_rounded, color: scheme.primary),
            const SizedBox(width: 10),
            const Text('LocalConnect', style: TextStyle(fontWeight: FontWeight.w800)),
          ],
        ),
        actions: [
          if (isWide)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 4),
              child: KiteButton.secondary(
                onPressed: () => setState(() => _selectedIndex = 3),
                child: const Text('For businesses'),
              ),
            ),
          const SizedBox(width: 8),
          Padding(
            padding: const EdgeInsets.only(right: 16),
            child: IconButton.filledTonal(
              tooltip: 'Account',
              onPressed: () {},
              icon: const Icon(Icons.person_outline),
            ),
          ),
        ],
      ),
      body: Row(
        children: [
          if (isWide)
            NavigationRail(
              selectedIndex: _selectedIndex,
              onDestinationSelected: (index) => setState(() => _selectedIndex = index),
              labelType: NavigationRailLabelType.all,
              destinations: _destinations
                  .map((item) => NavigationRailDestination(
                        icon: item.icon,
                        selectedIcon: item.selectedIcon,
                        label: Text(item.label),
                      ))
                  .toList(),
            ),
          Expanded(
            child: Center(
              child: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 1180),
                child: ListView(
                  padding: EdgeInsets.symmetric(
                    horizontal: isMedium ? 32 : 20,
                    vertical: 28,
                  ),
                  children: [
                    Container(
                      padding: EdgeInsets.all(isMedium ? 32 : 22),
                      decoration: BoxDecoration(
                        borderRadius: BorderRadius.circular(28),
                        gradient: LinearGradient(
                          begin: Alignment.topLeft,
                          end: Alignment.bottomRight,
                          colors: [scheme.primaryContainer, scheme.surfaceContainerHighest],
                        ),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            'Discover what’s local.',
                            style: Theme.of(context).textTheme.headlineMedium?.copyWith(
                                  fontWeight: FontWeight.w800,
                                  color: scheme.onPrimaryContainer,
                                ),
                          ),
                          const SizedBox(height: 8),
                          Text(
                            'Find trusted businesses, services and people in your community.',
                            style: Theme.of(context).textTheme.bodyLarge?.copyWith(
                                  color: scheme.onPrimaryContainer,
                                ),
                          ),
                          const SizedBox(height: 22),
                          TextField(
                            controller: _searchController,
                            textInputAction: TextInputAction.search,
                            decoration: InputDecoration(
                              hintText: 'Search businesses, services or categories',
                              prefixIcon: const Icon(Icons.search),
                              suffixIcon: IconButton(
                                tooltip: 'Search',
                                onPressed: () {},
                                icon: const Icon(Icons.arrow_forward_rounded),
                              ),
                              filled: true,
                              fillColor: scheme.surface,
                            ),
                            onSubmitted: (_) {},
                          ),
                        ],
                      ),
                    ),
                    const SizedBox(height: 18),
                    apiStatus.when(
                      data: (connected) => Align(
                        alignment: Alignment.centerLeft,
                        child: Chip(
                          avatar: Icon(
                            connected ? Icons.cloud_done_outlined : Icons.cloud_off_outlined,
                            size: 18,
                            color: connected ? scheme.primary : scheme.error,
                          ),
                          label: Text(connected ? 'Platform connected' : 'Reconnecting to platform'),
                          side: BorderSide(color: connected ? scheme.primary.withValues(alpha: .25) : scheme.error.withValues(alpha: .25)),
                        ),
                      ),
                      loading: () => const Align(
                        alignment: Alignment.centerLeft,
                        child: Chip(
                          avatar: SizedBox(width: 14, height: 14, child: CircularProgressIndicator(strokeWidth: 2)),
                          label: Text('Connecting to platform'),
                        ),
                      ),
                      error: (_, _) => const SizedBox.shrink(),
                    ),
                    const SizedBox(height: 18),
                    Text('Explore categories', style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
                    const SizedBox(height: 14),
                    const Wrap(
                      spacing: 12,
                      runSpacing: 12,
                      children: [
                        _CategoryChip(icon: Icons.restaurant_outlined, label: 'Food & dining'),
                        _CategoryChip(icon: Icons.home_repair_service_outlined, label: 'Home services'),
                        _CategoryChip(icon: Icons.health_and_safety_outlined, label: 'Health & care'),
                        _CategoryChip(icon: Icons.directions_car_outlined, label: 'Transport'),
                        _CategoryChip(icon: Icons.shopping_bag_outlined, label: 'Shopping'),
                        _CategoryChip(icon: Icons.school_outlined, label: 'Education'),
                      ],
                    ),
                    const SizedBox(height: 32),
                    Row(
                      children: [
                        Expanded(
                          child: Text('Businesses near you', style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
                        ),
                        TextButton(onPressed: () {}, child: const Text('View all')),
                      ],
                    ),
                    const SizedBox(height: 10),
                    SizedBox(
                      height: 190,
                      child: KiteCard(
                        child: Padding(
                          padding: const EdgeInsets.symmetric(horizontal: 24, vertical: 20),
                          child: Column(
                            mainAxisAlignment: MainAxisAlignment.center,
                            children: [
                              Icon(Icons.store_mall_directory_outlined, size: 42, color: scheme.primary),
                              const SizedBox(height: 12),
                              Text('Local listings are coming online', style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
                              const SizedBox(height: 6),
                              Text(
                                'Business profiles will appear here as owners join and publish their listings.',
                                textAlign: TextAlign.center,
                                style: Theme.of(context).textTheme.bodyMedium?.copyWith(color: scheme.onSurfaceVariant),
                              ),
                            ],
                          ),
                        ),
                      ),
                    ),
                    const SizedBox(height: 28),
                    Card(
                      child: ListTile(
                        contentPadding: const EdgeInsets.all(18),
                        leading: CircleAvatar(
                          backgroundColor: scheme.secondaryContainer,
                          child: Icon(Icons.storefront_outlined, color: scheme.onSecondaryContainer),
                        ),
                        title: const Text('Own a local business?', style: TextStyle(fontWeight: FontWeight.w700)),
                        subtitle: const Text('Create your free listing and manage customer enquiries with BizAssist.'),
                        trailing: const Icon(Icons.arrow_forward),
                        onTap: () => setState(() => _selectedIndex = 3),
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ],
      ),
      bottomNavigationBar: isWide
          ? null
          : NavigationBar(
              selectedIndex: _selectedIndex,
              onDestinationSelected: (index) => setState(() => _selectedIndex = index),
              destinations: _destinations,
            ),
    );
  }
}

class _CategoryChip extends StatelessWidget {
  const _CategoryChip({required this.icon, required this.label});

  final IconData icon;
  final String label;

  @override
  Widget build(BuildContext context) {
    return ActionChip(
      avatar: Icon(icon, size: 18),
      label: Text(label),
      onPressed: () {},
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 10),
      shape: const StadiumBorder(),
    );
  }
}

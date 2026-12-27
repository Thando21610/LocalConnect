import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import '../auth/session.dart';

class AccountPage extends ConsumerWidget {
  const AccountPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final user = ref.watch(sessionProvider).user;
    if (user == null) return const SizedBox.shrink();
    final session = ref.read(sessionProvider.notifier);
    final role = switch (user.role) { Role.customer => 'Customer', Role.businessOwner => 'Business owner', Role.admin => 'Administrator' };
    return PageBody(
      title: 'Your account',
      maxWidth: 560,
      children: [
        KiteCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(user.displayName, style: Theme.of(context).textTheme.titleLarge),
              Text(user.email),
              if (user.phone != null) Text(user.phone!),
              const SizedBox(height: 8),
              KiteBadge(role, tone: KiteTone.info),
            ],
          ),
        ),
        const SizedBox(height: 16),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            FilledButton.tonal(
              onPressed: () => showFormDialog(
                context,
                title: 'Edit profile',
                submitLabel: 'Save profile',
                success: 'Profile saved',
                fields: [
                  FieldSpec('displayName', 'Your name', initial: user.displayName, required: true),
                  FieldSpec('phone', 'Phone (optional)', initial: user.phone ?? '', keyboard: TextInputType.phone),
                ],
                onSubmit: (v) => session.updateProfile(v['displayName']!, v['phone']!),
              ),
              child: const Text('Edit profile'),
            ),
            OutlinedButton(
              onPressed: () => showFormDialog(
                context,
                title: 'Change password',
                submitLabel: 'Update password',
                success: 'Password changed. Other devices have been signed out.',
                fields: const [
                  FieldSpec('currentPassword', 'Current password', required: true, obscure: true),
                  FieldSpec('newPassword', 'New password', required: true, obscure: true),
                ],
                onSubmit: (v) => session.changePassword(v['currentPassword']!, v['newPassword']!),
              ),
              child: const Text('Change password'),
            ),
            TextButton.icon(onPressed: session.signOut, icon: const Icon(Icons.logout), label: const Text('Sign out')),
          ],
        ),
      ],
    );
  }
}

# Nebulaware Uploader for Unity

Builds avatars and worlds and uploads them to a Nebulaware server, for PC and Quest.

It works next to the VRChat SDK in your project. It calls the SDK's public build functions,
contains no SDK files and changes none. Get the SDK from VRChat; its own licence applies to it.

## Install

1. Open your avatar or world project in **Unity 2019.4.31f1** with the VRChat SDK (SDK3, 2022).
   Its last version for that Unity is 3.1.9.
2. Open `nebulaware-uploader.unitypackage` (**Assets > Import Package > Custom Package**) and import it all.
   Or copy this folder into the project's `Packages` folder. Not both.
3. Open **Nebulaware > Uploader** and sign in with your account on the server.

If the menu does not appear, look in the Console. "The name 'VRC' could not be found" means
that the SDK is missing.

## Upload

- **Avatar:** put it in the scene, choose it in the window, name it, and press *Build and upload*.
- **World:** press *World* at the top and open its scene. If it has no VRC Scene Descriptor yet, press *Make this
  scene a world* and move the new `VRCWorld` object to where people should arrive. The rest is the same.
  You don't need to sign in to the VRChat SDK.
- **Quest:** switch the build target to Android and upload again. Both builds share one entry.

The ID is kept in the Pipeline Manager, as with the SDK. To upload something as a new entry,
detach the ID there first.

Your password is used once to sign in and is not kept. You sign in again after restarting Unity.

// SPDX-License-Identifier: GPL-3.0-only
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDKBase;

namespace Nebulaware.Uploader
{
    internal sealed class UploaderWindow : EditorWindow
    {
        private const string ServerKey = "Nebulaware.Server";
        private const string DefaultServer = "https://vrc.example.com";

        [NonSerialized] private ServerClient _server;
        [NonSerialized] private Account _me;
        [NonSerialized] private Limits _limits;
        [NonSerialized] private string _password = "";
        [NonSerialized] private Content _content;

        [SerializeField] private string _address;
        [SerializeField] private string _user = "";
        [SerializeField] private UploadDetails _details = new UploadDetails();
        [SerializeField] private bool _hasRights;
        [SerializeField] private ContentKind _kind;

        private Vector2 _scroll;
        private string _message;
        private MessageType _messageType;

        [MenuItem("Nebulaware/Uploader")]
        public static void Open() => GetWindow<UploaderWindow>("Nebulaware").minSize = new Vector2(340, 420);

        private void OnEnable()
        {
            if (string.IsNullOrEmpty(_address)) _address = EditorPrefs.GetString(ServerKey, DefaultServer);
            EditorSceneManager.sceneOpened += OnSceneOpened;
            _kind = Content.Guess();
            if (_content == null) _content = Content.InScene(_kind);
            if (_content != null && _details.name == "") _details.name = _content.SuggestedName;
        }

        private void OnDisable() => EditorSceneManager.sceneOpened -= OnSceneOpened;

        private void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (mode != OpenSceneMode.Single) return;
            _kind = Content.Guess();
            Choose(Content.InScene(_kind));
        }

        private void OnHierarchyChange()
        {
            if (_content != null && _content.Exists) return;
            Content found = Content.InScene(_kind);
            if (found != null) Choose(found);
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUIUtility.labelWidth = 120;
            EditorGUILayout.Space();
            if (_me == null) SignInForm();
            else UploadForm();
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _messageType);
            EditorGUILayout.EndScrollView();
        }

        private void SignInForm()
        {
            GUILayout.Label("Sign in to your server", EditorStyles.boldLabel);
            _address = EditorGUILayout.TextField("Server", _address);
            _user = EditorGUILayout.TextField("Username", _user);
            _password = EditorGUILayout.PasswordField("Password", _password);
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(_user.Trim() == "" || _password == ""))
            {
                if (GUILayout.Button("Sign in", GUILayout.Height(30))) Try(SignIn);
            }
        }

        private void SignIn()
        {
            var server = new ServerClient(_address.Trim());
            Account me = server.SignIn(_user.Trim(), _password);
            _password = "";
            _limits = server.GetLimits();
            _server = server;
            _me = me;
            _address = server.Address;
            EditorPrefs.SetString(ServerKey, server.Address);
            LoadDetails();
        }

        private void UploadForm()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(_me.displayName, EditorStyles.boldLabel);
                if (GUILayout.Button("Sign out", GUILayout.Width(80)))
                {
                    Try(() => { _server.SignOut(); _me = null; });
                    GUIUtility.ExitGUI();
                }
            }
            GUILayout.Label($"Storage: {Size.Text(_limits.usedBytes)} of {Size.Text(_limits.maxBytes)}", EditorStyles.miniLabel);
            EditorGUILayout.Space();

            var kind = (ContentKind)GUILayout.Toolbar((int)_kind, new[] { "Avatar", "World" }, GUILayout.Height(26));
            if (kind != _kind)
            {
                _kind = kind;
                Choose(Content.InScene(kind));
                GUIUtility.ExitGUI();
            }
            EditorGUILayout.Space();

            bool isWorld = _kind == ContentKind.World;
            if (isWorld && (_content == null || !_content.Exists))
            {
                NoWorldYet();
                return;
            }
            ChooseField(isWorld);
            _details.name = EditorGUILayout.TextField("Name", _details.name);
            _details.description = EditorGUILayout.TextField("Description", _details.description);
            if (isWorld) _details.capacity = EditorGUILayout.IntSlider("Room for", _details.capacity, 1, 80);
            _details.isPublic = EditorGUILayout.Toggle(isWorld ? "List it for everyone" : "Let anyone wear it", _details.isPublic);
            _details.newPicture = EditorGUILayout.Toggle("Take a new picture", _details.newPicture);
            if (isWorld && _details.newPicture) EditorGUILayout.LabelField(" ", "The picture is what the Scene window shows.", EditorStyles.miniLabel);
            _hasRights = EditorGUILayout.ToggleLeft("I made this, or I have permission to upload it", _hasRights);

            if (isWorld && !WorldBuilder.LayersReady)
            {
                LayersMissing();
                return;
            }
            string obstacle = Obstacle();
            if (obstacle != null) EditorGUILayout.HelpBox(obstacle, MessageType.Warning);
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(obstacle != null || !_hasRights || _details.name.Trim() == ""))
            {
                if (GUILayout.Button($"Build and upload for {Platform.Label}", GUILayout.Height(34)))
                {
                    Try(Upload);
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void LayersMissing()
        {
            EditorGUILayout.HelpBox("This project's layers aren't the game's yet, so people could fall through floors or walk through walls.", MessageType.Warning);
            if (!GUILayout.Button("Set up the layers", GUILayout.Height(30))) return;
            if (EditorUtility.DisplayDialog("Set up the layers", "This gives the project the game's layers and collisions. "
                + "Layers you made yourself move down the list, so objects on those have to be put on them again.", "Set up", "Cancel"))
            {
                Try(WorldBuilder.SetUpLayers);
            }
            GUIUtility.ExitGUI();
        }

        private void NoWorldYet()
        {
            if (!Content.CanMakeWorlds)
            {
                EditorGUILayout.HelpBox("This project has the SDK for avatars. To upload a world, use a project with the Worlds SDK.", MessageType.Warning);
                return;
            }
            EditorGUILayout.HelpBox("The open scene isn't a world yet. Open your world's scene, or turn this one into a world. "
                + "That adds an object named VRCWorld: people arrive where it stands, so move it to where they should.", MessageType.Info);
            if (GUILayout.Button("Make this scene a world", GUILayout.Height(30))) Try(() => Choose(Content.MakeWorld()));
        }

        private void ChooseField(bool isWorld)
        {
            if (isWorld)
            {
                EditorGUILayout.LabelField("World", _content.Object.scene.name);
                return;
            }
            var now = _content != null && _content.Exists ? (VRC_AvatarDescriptor)_content.Descriptor : null;
            var chosen = (VRC_AvatarDescriptor)EditorGUILayout.ObjectField("Avatar", now, typeof(VRC_AvatarDescriptor), true);
            if (chosen != now) Choose(chosen == null ? null : new Content(chosen));
        }

        private void Choose(Content content)
        {
            _content = content;
            _message = null;
            _hasRights = false;
            _details = new UploadDetails { name = content == null ? "" : content.SuggestedName };
            if (_me != null) Try(LoadDetails);
            Repaint();
        }

        private void LoadDetails()
        {
            if (_content == null || !_content.Exists || _content.Id == null) return;
            ContentRecord record = _server.Find(_content.Kind, _content.Id);
            if (record == null || record.authorId != _me.id) return;
            _details.name = record.name;
            _details.description = record.description;
            _details.isPublic = record.releaseStatus == "public";
            _details.newPicture = false;
            if (record.capacity > 0) _details.capacity = record.capacity;
        }

        private string Obstacle()
        {
            if (!_limits.allowed) return "Uploads are switched off on this server.";
            if (Application.isPlaying) return "Leave Play mode first.";
            if (_content == null || !_content.Exists) return "Choose an avatar in the scene. It needs a VRC Avatar Descriptor.";
            if (EditorUtility.IsPersistent(_content.Object)) return "Drag the avatar into the scene first.";
            if (Platform.Current == null) return "Switch to Windows or Android in File > Build Settings.";
            if (Platform.IsNewer(Application.unityVersion, _limits.unityVersion))
            {
                return $"The game on this server runs Unity {_limits.unityVersion} and can't load what {Application.unityVersion} makes. Open the project in {_limits.unityVersion}.";
            }
            return null;
        }

        private void Upload()
        {
            _details.name = _details.name.Trim();
            ContentRecord record = UploadJob.Run(_server, _me, _limits, _content, _details);
            _limits = _server.GetLimits();
            _details.newPicture = false;
            Say(_content.Kind == ContentKind.Avatar
                ? $"{record.name} is uploaded. Wear it from the website, or from Avatars in the game."
                : $"{record.name} is uploaded. Open it from the website, or from Worlds in the game.", MessageType.Info);
        }

        private void Say(string message, MessageType type)
        {
            _message = message;
            _messageType = type;
        }

        private void Try(Action action)
        {
            _message = null;
            try
            {
                action();
            }
            catch (OperationCanceledException e)
            {
                Say(e.Message, MessageType.Info);
            }
            catch (ServerException e)
            {
                if (e.Status == 401) _me = null;
                Say(e.Message, MessageType.Error);
            }
            catch (Exception e)
            {
                Say(e.Message, MessageType.Error);
                if (!(e is BuildException) && !(e is ArgumentException)) Debug.LogException(e);
            }
            Repaint();
        }
    }
}
